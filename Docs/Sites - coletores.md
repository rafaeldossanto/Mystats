# Sites — coletores (T08 e vendas)

Projeto `src/Mystats.Sources.Sites`, testes em `tests/Mystats.Sources.Sites.Tests`. Liga-se no host com `services.AddMystatsSitesSource()` (depois de `AddMystatsCore` e `AddMystatsData`): registra **dois** coletores como `ICollector`, a sonda HTTP e o cliente tipado da Cloudflare. Os dois leem os sites de `settings.json` (`sites`).

O terceiro, `sites.sales` (vendas pela Stripe), só o app registra, com `services.AddMystatsSalesSource()`: o worker do servidor não o tem.

## Configuração

Cada site em `settings.json` pode ter estes campos (todos são identificadores, **nenhum é segredo**):

```json
{
  "sites": [
    {
      "id": "exemplo",
      "name": "Exemplo",
      "url": "https://exemplo.com",
      "cloudflareZoneId": "0123456789abcdef0123456789abcdef",
      "webAnalyticsSiteTag": "fedcba9876543210fedcba9876543210",
      "cloudflareAccountId": "00112233445566778899aabbccddeeff"
    }
  ]
}
```

| Campo | Para quê |
|---|---|
| `id` | chave do site no banco (`sites_daily.site`, `sites_checks.site`, `sites_sales.site`) e no nome da chave da Stripe no cofre |
| `url` | endereço checado pelo `sites.uptime` (`http` ou `https`) |
| `cloudflareZoneId` | site **com proxy** (nuvem laranja): visitas, páginas mais vistas, requisições e países |
| `webAnalyticsSiteTag` + `cloudflareAccountId` | site com o **Web Analytics**: de onde vêm as visitas e, num site **sem proxy**, também as visitas, as páginas e os países. A consulta é por conta, então os dois são obrigatórios |

Um site pode ter os dois conjuntos, e com proxy vale a pena: só o Web Analytics sabe a origem das visitas. O token da Cloudflare **não** fica no arquivo: vai no Gerenciador de Credenciais (`Mystats:CloudflareApiToken`, pela tela de Configurações) ou na variável `MYSTATS_CLOUDFLARE_API_TOKEN`.

### Token da Cloudflare, só leitura (passo a passo)

1. No painel da Cloudflare, abra **My Profile → API Tokens → Create Token → Create Custom Token**.
2. Dê um nome (por exemplo, `Mystats (leitura)`).
3. Em **Permissions**, acrescente:
   - **Zone → Analytics → Read** (zonas com proxy);
   - **Account → Account Analytics → Read** (Web Analytics).
4. Em **Zone Resources**, escolha *Include → Specific zone* (ou todas as zonas da conta) e, em **Account Resources**, *Include →* a sua conta. Não dê escrita a nada.
5. Crie o token e copie o valor **uma vez**: a Cloudflare não o mostra de novo. Cole-o na tela de Configurações do Mystats (ele só mostra "configurado").

Onde achar os identificadores:

- **Zone ID** e **Account ID**: na página de visão geral do domínio, na barra lateral direita, seção *API*.
- **Site tag do Web Analytics**: em *Web Analytics → Manage site*, é o último trecho do endereço da página (o `token` do script JavaScript **não** é o site tag). Esse dado vem de relatos da comunidade, não da documentação oficial: se a consulta voltar vazia, confira-o.

## `sites.uptime` — a cada 5 minutos

Para cada site com `id` e `url` válidos (`http`/`https`; ids repetidos valem uma vez), faz um `GET`:

- lê só os cabeçalhos da resposta (`ResponseHeadersRead`), com **10 s** de limite e até **5 redirecionamentos**; uma conexão nova por checagem, para o handshake TLS sempre acontecer;
- **só endereços públicos**: a sonda resolve o nome ela mesma e só conecta nos endereços públicos que obteve (`PublicAddress`), na primeira conexão e em cada redirecionamento, sem proxy. Loopback, redes privadas (10/8, 172.16/12, 192.168/16), 100.64/10 (CGNAT e Tailscale), link-local (169.254/16, onde fica o serviço de metadados da AWS), multicast, faixas reservadas e de documentação, e no IPv6 tudo fora de `2000::/3` (ULA, link-local) ficam de fora; um IPv4 dentro de IPv6 (mapeado ou NAT64) vale como IPv4. Um site que resolva ou redirecione para um desses endereços conta como fora do ar e **não recebe nenhuma conexão**. Na EC2 o worker usa a rede do host, então um site que mudasse de dono não consegue fazê-lo consultar serviços internos;
- **no ar** = status 2xx ou 3xx. 4xx, 5xx e "não respondeu" (recusou, esgotou o tempo, certificado rejeitado) gravam `isUp = false`. **Site fora do ar é dado, não erro do coletor**;
- **latência** em milissegundos até os cabeçalhos, medida com `TimeProvider.GetTimestamp`;
- **dias até o certificado vencer** (arredondado para baixo; negativo se já venceu) a partir do certificado apresentado no handshake. O callback de validação TLS só **registra** a validade e devolve o veredito normal (`SslPolicyErrors.None`): um certificado inválido continua derrubando a checagem, e os dias restantes ficam gravados;
- um laço de redirecionamentos termina no último 3xx, que conta como "no ar" (a regra é 2xx/3xx).

Grava em `sites_checks` (`site`, `at`, `isUp`, `httpStatus`, `latencyMs`, `certificateDaysLeft`; expira em 30 dias). Nenhum site configurado → `NotConfigured`. A sonda fica atrás de `ISiteProbe`, para testar com fake.

## `sites.analytics` — a cada 1 hora

`POST https://api.cloudflare.com/client/v4/graphql`, `Authorization: Bearer <token>`, um site por consulta, com as identificações em `variables` (nunca no texto da consulta).

**Zona** (`cloudflareZoneId`):

```graphql
query ($zoneTag: string, $from: Date!, $to: Date!) {
  viewer { zones(filter: { zoneTag: $zoneTag }) {
    httpRequests1dGroups(limit: 40, filter: { date_geq: $from, date_leq: $to }, orderBy: [date_ASC]) {
      dimensions { date }
      sum { requests bytes countryMap { clientCountryName requests } }
      uniq { uniques }
    }
  } }
}
```

**Navegadores da zona** (também `cloudflareZoneId`):

```graphql
query ($zoneTag: string, $from: Date!, $to: Date!) {
  viewer { zones(filter: { zoneTag: $zoneTag }) {
    pages: httpRequestsAdaptiveGroups(limit: 10000, filter: { date_geq: $from, date_leq: $to, requestSource: "eyeball",
        clientRequestHTTPMethodName: "GET", edgeResponseStatus: 200, edgeResponseContentTypeName: "html",
        verifiedBotCategory: "", userAgentBrowser_neq: "Unknown" }, orderBy: [count_DESC]) {
      count
      sum { visits }
      avg { sampleInterval }
      dimensions { date userAgent clientRequestPath }
    }
    assets: httpRequestsAdaptiveGroups(limit: 10000, filter: { date_geq: $from, date_leq: $to, requestSource: "eyeball",
        edgeResponseStatus_in: [200, 304],
        edgeResponseContentTypeName_in: ["css", "js", "png", "jpeg", "webp", "svg", "gif", "ico", "ttf", "woff", "woff2"] }, orderBy: [count_DESC]) {
      count
      dimensions { date userAgent }
    }
  } }
}
```

**Web Analytics** (`webAnalyticsSiteTag` + `cloudflareAccountId`):

```graphql
query ($accountTag: string, $siteTag: string, $from: Date!, $to: Date!) {
  viewer { accounts(filter: { accountTag: $accountTag }) {
    rumPageloadEventsAdaptiveGroups(limit: 40, filter: { siteTag: $siteTag, date_geq: $from, date_leq: $to }, orderBy: [date_ASC]) {
      count
      sum { visits }
      dimensions { date }
    }
    countries: rumPageloadEventsAdaptiveGroups(limit: 5000, filter: { siteTag: $siteTag, date_geq: $from, date_leq: $to }, orderBy: [date_ASC]) {
      count
      dimensions { date countryName }
    }
    pages: rumPageloadEventsAdaptiveGroups(limit: 5000, filter: { … }, orderBy: [count_DESC]) {
      count
      dimensions { date requestPath }
    }
    referrers: rumPageloadEventsAdaptiveGroups(limit: 5000, filter: { … }, orderBy: [count_DESC]) {
      sum { visits }
      dimensions { date refererHost }
    }
  } }
}
```

(No coletor a consulta vai numa linha só, como a Cloudflare pede.)

Mapeamento para `sites_daily`:

| Campo | Com zona | Sem zona, ou dia sem nenhuma requisição pela zona |
|---|---|---|
| `requests`, `uniqueVisitors`, `bytes` | conjunto diário da zona, **com os robôs** | vazio |
| `countries` | requisições por país (`countryMap`), com os robôs | páginas vistas por país |
| `visits`, `pageViews`, `pages` | navegadores da zona, **sem os robôs** (abaixo) | Web Analytics |
| `referrers` | Web Analytics, se o site tiver | Web Analytics |

**Visitas sem os robôs** (`BrowserVisits`). Num site pequeno, a maior parte das visitas que a Cloudflare conta é de robôs, e muitos dizem ser um navegador comum: o nome não prova nada. O que os entrega é que baixam a página e mais nada, enquanto um navegador baixa também o que a página precisa para aparecer. Então, em cada dia, só contam as visitas dos navegadores (`userAgent`) que baixaram pelo menos um estilo, script, fonte ou imagem para cada 4 páginas (uma parte pode estar no cache deles). O `userAgent` só é comparado, nunca gravado, e o IP nem é pedido. É uma estimativa: um robô que desenha a página inteira ainda conta, e um navegador com tudo no cache fica de fora.

**Por que não o Web Analytics para as visitas:** ele guarda uma amostra de cerca de 1 em cada 10, então quase todo dia de um site pequeno saía com zero.

**Páginas** (`{ path, views }`) e **origens** (`{ host, visits }`): até 50 de cada por dia, textos de até 200 caracteres. O caminho não leva o que vem depois do `?`. A origem é o domínio da página que tinha o link, sem `www.`; vazia é acesso direto (digitado, favorito ou aplicativo). Um link do próprio site não é origem. A tela de um site soma os 30 dias em "Páginas mais vistas" e "De onde vêm as visitas"; cada cartão só aparece quando há o que mostrar, e o das origens só quando alguma visita veio de outro site.

**Países:** os códigos são os da Cloudflare: ISO de duas letras, `T1` para a rede Tor e `XX` para origem desconhecida. A tela de Sites soma os 30 dias no globo e na lista "Países", e diz embaixo o que foi contado.

- **Janela:** um site sem nenhum dia lido nos últimos 30 (ou lido antes de existirem os países e as páginas) lê **30 dias**, terminando hoje; depois, continua do último dia lido, com pelo menos **os últimos 3 dias**, porque os dias recentes ainda mudam. Um site novo tem a sua própria janela de 30 dias.
- **De 3 em 3 dias:** os conjuntos amostrados (navegadores da zona e Web Analytics) são lidos em janelas de 3 dias, porque numa janela longa a Cloudflare amostra mais e perde visitas. São 10 consultas de cada na primeira leitura e uma nas seguintes.
- **Dia sem número não é zero:** dos dias mais antigos a Cloudflare guarda só 1 em cada 10 registros. Se sobraram menos de 100, as visitas do dia ficam **vazias** (a tela mostra um intervalo no gráfico) em vez de um número chutado. Um dia sem nenhuma página só vira zero se estiver nos últimos 3 e tiver tido requisições.
- **O dia é a data da Cloudflare, em UTC** (`yyyy-MM-dd`), não o dia local do PC: perto da meia-noite de Brasília, o "hoje" da Cloudflare pode já ser o dia seguinte. As telas leem por dia local, então a diferença de até 3 horas aparece nesses dias de borda.
- A Cloudflare não devolve os dias sem tráfego: dentro da janela de uma consulta que deu certo, eles são gravados com **zero**. O que uma consulta que falhou não trouxe **mantém o valor já gravado**.

### Erros

| Situação | Resultado |
|---|---|
| sem token | `NotConfigured`: "O token da Cloudflare não está configurado." (nada é enviado) |
| nenhum site com zona, ou com site tag **e** ID da conta | `NotConfigured` |
| HTTP 401 ou 403 | `Unauthorized`, encerra a coleta |
| HTTP 429 | `RateLimited`, com o `Retry-After` (segundos ou data), encerra a coleta |
| rede ou tempo esgotado (20 s) | `Network`, encerra a coleta |
| HTTP 5xx, outro 4xx, JSON ilegível ou data inválida numa linha | `ProviderError` (resposta ilegível encerra a coleta; uma data inválida conta como erro do site) |
| `errors` no JSON do GraphQL de **um** site (dataset fora do plano, janela grande demais, zona que o token não vê) | segue com os outros sites, grava o que veio e termina com `ProviderError`: "A Cloudflare não devolveu os dados de um ou mais sites (o plano ou o período pode não permitir)." |

As mensagens são fixas, em português, e nunca levam domínio, zona, conta, token ou conteúdo da resposta. O cliente não escreve log e o log de requisições do `HttpClient` é removido. O texto dos `errors` do GraphQL nem é lido, porque pode citar a consulta.

## `sites.sales` — a cada 1 hora

Lê o que cada site vendeu pela Stripe. **Só existe na tela quando existe venda:** o cartão, o gráfico, a coluna "Líquido" e a linha no resumo aparecem para um site com pelo menos um pagamento nos últimos 365 dias. Um site com chave e sem venda continua igual aos outros.

### Uma chave por site

Todo o movimento de uma conta da Stripe conta para o site que tem a chave dela, então **cada site que vende precisa da sua própria conta** (a Stripe deixa ter várias contas no mesmo login). A chave vai em *Configurações → Sites → o site → Vendas pela Stripe*, e fica no Gerenciador de Credenciais como `Mystats:StripeKey:<id do site>`. Não há variável de ambiente nem cópia na AWS: as vendas são sempre lidas por este PC, mesmo com a coleta no servidor. Remover o site e salvar apaga a chave dele.

Só entra **chave restrita do modo real** (`rk_live_`), que o app confere com a Stripe antes de guardar. A chave secreta (`sk_`) é recusada porque pode movimentar dinheiro; a de teste (`rk_test_`), porque traria vendas que não aconteceram.

Passo a passo na Stripe, com a conta do site selecionada e o modo de teste desligado:

1. Abra **Desenvolvedores → Chaves de API** e crie uma chave restrita (*Create restricted key*; em telas mais novas, *Create secret key* e depois permissões personalizadas).
2. Dê um nome, por exemplo `Mystats (leitura)`.
3. Em **Balance** (saldo), escolha **Read** (leitura). Deixe todo o resto em *None*.
4. Crie a chave e copie o valor: a Stripe o mostra uma vez só.

### O que é lido e como a conta é feita

`GET https://api.stripe.com/v1/balance_transactions`, em páginas de 100, filtrado por `created`. São só os movimentos do saldo: nenhum dado de cliente ou de cartão. De cada um o app usa `id`, `amount`, `fee`, `currency`, `created` e `reporting_category`; a descrição não é lida.

| Linha | De onde vem (`reporting_category`) |
|---|---|
| Faturamento | `charge`, menos `charge_failure` (pagamento que falhou dias depois) e `partial_capture_reversal` |
| Devoluções e ajustes | `refund`, `refund_failure`, `dispute`, `dispute_reversal`, `other_adjustment` |
| Taxas da Stripe | o campo `fee` de todos os movimentos acima, mais `fee`, `tax` e `network_cost` |
| **Lucro líquido** | faturamento − devoluções e ajustes − taxas |

O resto só muda o dinheiro de lugar (saque para o banco, depósito, transferência, reserva, adiantamento) e fica de fora. **O líquido é o que sobra na Stripe**: não desconta hospedagem, anúncios nem os impostos da empresa.

Grava em `sites_sales` um documento por site e dia local (`site`, `day`, `keyMark`, `amounts[]` com `currency`, `gross`, `refunds`, `fees`, `net`, `count`), inclusive os dias sem movimento. Moedas diferentes nunca são somadas entre si; o gráfico usa a que tem mais pagamentos.

- **Janela:** na primeira vez, os últimos **365 dias**, de 31 em 31, gravando a cada janela (uma leitura interrompida continua de onde parou). Depois, a partir de 2 dias antes do último dia gravado.
- **Troca de chave:** `keyMark` são os 8 primeiros caracteres do SHA-256 da chave. Uma chave nova lê os 365 dias outra vez, para uma conta não ficar misturada com a outra.
- O problema de um site não impede a leitura dos outros; a coleta termina com esse problema. Só a falta de rede encerra tudo.

| Situação | Resultado |
|---|---|
| nenhum site com chave | `NotConfigured` (não aparece nem gera alerta) |
| HTTP 401 | `Unauthorized`: "A Stripe recusou a chave. Ela pode ter sido apagada ou ter vencido." |
| HTTP 403 | `Unauthorized`: "A chave da Stripe não tem a permissão de leitura do saldo (Balance)." |
| HTTP 429 | `RateLimited`, com o `Retry-After` |
| rede ou tempo esgotado (30 s) | `Network` |
| HTTP 5xx, outro 4xx ou resposta ilegível | `ProviderError` |

Depois de 3 intervalos sem sucesso, o sino avisa "coleta atrasada". As mensagens nunca citam a chave, o site ou um valor.

## Limites e pendências

- **As vendas ainda não foram conferidas com uma conta real da Stripe:** os testes usam uma Stripe falsa, feita a partir da documentação e dos tipos do pacote oficial. Na primeira venda, compare o líquido com o relatório de saldo do painel da Stripe.

- **As três consultas foram conferidas em 22/12/2026 numa conta real do plano gratuito**, cobrindo 30 dias, e responderam sem erro. O `httpRequestsAdaptiveGroups` aceita até 30 dias nesse plano, e a origem das visitas (`clientRefererHost`) não está liberada nele. Os nomes do Web Analytics (`rumPageloadEventsAdaptiveGroups`, `siteTag`, `sum { visits }`, `count`, `countryName`) não estão na documentação pública da Cloudflare, então podem mudar sem aviso: o sintoma seria o `ProviderError` do último item da tabela acima.
- A retenção do `httpRequests1dGroups` por plano não está na documentação lida; a janela de 30 dias é pequena de propósito. O Web Analytics guarda eventos brutos por pouco tempo e amostra os mais antigos, então o histórico do Mystats (o snapshot diário) é a cópia que importa.
- A documentação não cita o `Retry-After`; o coletor repassa o `Retry-After` ao agendador quando ele vier.
- As visitas, as páginas e as origens que vêm do Web Analytics são amostradas (`sampleInterval`); o Mystats grava o que vem, sem corrigir. Por isso a soma das origens pode ser menor que o total de visitas.
- As visitas são de toda a zona: dois sites em subdomínios da mesma zona recebem os mesmos números.
- Em um site muito grande, a lista de 10.000 linhas por janela deixa de fora as combinações menos comuns de navegador e página.
- Fora desta tarefa: downloads das releases do GitHub (item opcional da T08) e o cartão da tela de Sites (T03).
