# Finanças — coletor da Pluggy (T05) e regras de finanças (T06)

Projeto `src/Mystats.Sources.Finance`, testes em `tests/Mystats.Sources.Finance.Tests`. Liga-se no host com `services.AddMystatsFinanceSource()` (depois de `AddMystatsCore` e `AddMystatsData`): registra o cliente tipado e o `FinanceCollector` como `ICollector`.

## O que o coletor faz

`SourceId = finance`, intervalo padrão de 6 h. Para cada Item ID das settings:

1. lê o item (`GET /items/{id}`) e as contas (`/accounts?itemId=`);
2. lê as transações de cada conta (`/v2/transactions`, paginação por cursor) desde a **última coleta com sucesso menos 30 dias**; na primeira vez, ou para um Item ID que ainda não tem contas gravadas, 365 dias;
3. lê as faturas dos cartões (`/bills?accountId=`) e os investimentos (`/investments?itemId=`);
4. faz upsert de tudo. Descrição e estabelecimento seguem em texto puro para o repositório, que os cifra;
5. reconcilia a janela de cada conta (abaixo).

No fim grava o retrato do dia em `finance_daily`: saldo total = contas correntes e poupanças; investido = soma dos investimentos; dívida de cartão = saldos dos cartões; patrimônio = saldo + investido − dívida. Só entram as contas dos Item IDs configurados, e o retrato não é gravado se nenhuma conta é conhecida.

## Erros

| Situação | Resultado |
|---|---|
| Client ID/Secret ou Item ID ausente | `NotConfigured` (nada é enviado à Pluggy) |
| 401 ou 403 | `Unauthorized`; um 401 num recurso renova a `apiKey` e tenta uma vez |
| 429 | `RateLimited`, com o `Retry-After` (segundos ou data) |
| falha de rede ou timeout (10 s) | `Network` |
| 5xx, outros 4xx, resposta ilegível | `ProviderError` |
| item pedindo ação, com falha, desatualizado ou com consentimento vencido | grava o que veio, grava o retrato e termina com `ProviderError`: "A conexão com o banco precisa ser atualizada no Meu Pluggy." |

Os erros de `ProviderError` de um item não impedem a leitura dos outros; os demais encerram a coleta na hora. As mensagens são fixas: nunca levam URL, ID, valor, descrição nem segredo, e o cliente não escreve log (o log de requisições do `HttpClient` é removido, porque imprimiria a URL com o Item ID).

## Regras do Wallet traduzidas

- `/auth` com `apiKey` de 2 h em memória, renovada 10 min antes; cabeçalho `X-API-KEY`; páginas de 500; `/v2/transactions` com `accountId`, `dateFrom`, `dateTo` e cursor `after` codificado de forma estrita.
- O cliente **não segue redirecionamentos** (`ApiHttpHandler`): um 3xx volta como falha, em vez de levar o cabeçalho `X-API-KEY` a outro domínio. Vale para todos os clientes de API (Pluggy, Google, Strava, Cloudflare).
- Sinal: conta corrente e poupança seguem o `type` (`DEBIT` sai, `CREDIT` entra; sem tipo, o sinal). **Cartão é o oposto**: valor positivo é compra (`Out`), negativo é pagamento ou estorno (`In`). O valor gravado é sempre positivo.
- Datas: um timestamp exatamente às 00:00 UTC é uma data de calendário e mantém o dia; qualquer outro é um instante real e é lido em `America/Sao_Paulo`. Data sem horário (`2026-12-10`) vale 00:00 UTC; timestamp sem fuso vale UTC; outro formato é erro.
- Dinheiro em `decimal`, arredondado ao centavo, meio para o par (como o `Money` do Wallet).
- Tipo da conta, status do item, tipo do investimento e a tabela de bancos do Meu Pluggy (código COMPE antes da primeira barra; XP e Rico pelo nome da conta).
- Faturas e investimentos recusados (403 com a chave aceita) não derrubam a coleta e não apagam o que já estava gravado.
- Posição de investimento totalmente resgatada fica com saldo zero (e quantidade zero).
- De cada investimento guarda-se também, quando a Pluggy manda: subtipo, código (ticker ou CNPJ), ISIN, moeda, quantidade, preço da cota e o dia dele, valor bruto, valor aplicado, resultado e vencimento.
- As movimentações de cada investimento (`GET /investments/{id}/transactions`) vão para `finance_investment_transactions`: compra, venda, rendimento, amortização, imposto ou transferência, com data, liquidação, quantidade, preço unitário, valor bruto, valor líquido e a soma das taxas (`expenses`). A descrição não é guardada. Na primeira vez que um investimento aparece a coleta lê o histórico inteiro (o preço médio precisa das compras antigas); depois, só a janela da coleta. Movimentações não são apagadas. Recusa (403) não derruba a coleta.

## O que ficou de fora ou muda

- **Estado da fatura.** A Pluggy só entrega faturas fechadas e não diz se foram pagas. Vencimento de hoje em diante vira `Closed`; vencimento passado vira `Paid`. O saldo do cartão é o que mostra a dívida de verdade.
- **Janela por item.** Além do "desde a última coleta", um Item ID que ainda não tem contas gravadas lê 365 dias, para um item novo não nascer com só 30.
- **Estabelecimento.** O Wallet não lê `merchant`; o Mystats guarda `merchant.name` (ou `businessName`) cifrado.
- Não vieram: webhooks, connect token, exclusão de item, auditoria de chamadas, limites de uso do "Atualizar" (o agendador e o `Retry-After` cuidam disso) e o número final da conta.

## Reconciliação da janela (T06)

A Pluggy pode apagar uma transação e recriá-la com outro ID. Depois de ler a janela de uma conta, o coletor chama `IFinanceTransactionRepository.DeleteMissingAsync(conta, de, até, idsLidos)` e remove o que estava gravado naquele intervalo e não voltou (mesma ideia da marcação de "removida" do Wallet). Só remove quando **tudo** isto vale:

- o item está `Ready` e o consentimento não venceu; um item `UPDATING`, com erro, desatualizado ou com consentimento vencido nunca é reconciliado;
- a leitura da conta terminou sem falha (uma página que falha no meio não apaga nada);
- a Pluggy devolveu pelo menos uma transação para a conta (resposta vazia não apaga o histórico);
- o intervalo vai da data inicial da janela até **ontem**. Hoje fica de fora, porque a Pluggy data em UTC e o dia do Mystats é o de São Paulo: uma transação do fim do dia não pode ser apagada por engano.

Só as contas lidas são tocadas, e só dentro da janela; o que é mais antigo ou de outra conta fica como está. A contagem de gravados da coleta não inclui as remoções. A segunda coleta seguida não remove nada.

## Gasto real (T06)

"Gasto" (mês, categorias e maiores despesas do `FinanceOverview`) soma só as saídas (`Out`) e **não conta**:

- **transferência entre contas próprias**: categoria `Same person transfer`, nas duas pernas (a que sai de uma conta e a que entra na outra). Isto **não está no Wallet**, que não tem essa exclusão; foi pedido para o Mystats;
- **pagamento de fatura** (categoria `Credit card payment`) saindo de conta corrente ou poupança. O gasto do cartão já entra pelas compras; contar o pagamento dobraria o valor;
- **aplicação em investimento** (`Investments` e os tipos dela, como `Automatic investment` e `Fixed income`) saindo de uma conta que não é cartão: o dinheiro continua sendo do dono. O resgate, na volta, não é entrada; dividendos e rendimentos são.

A Pluggy muitas vezes dá a uma das pernas uma categoria que não diz o que ela é. Por isso o `MoneyFlow` (`Mystats.Data/Overview`) procura a outra perna, pelo **mesmo valor**, entre todas as contas ligadas:

- saída de uma conta com um crédito de pagamento num cartão (pela categoria ou pelo texto, `Card.PaymentHint`) até 3 dias antes ou depois: é pagamento de fatura, seja qual for a categoria da saída;
- saída de uma conta com uma entrada em outra: é transferência própria quando uma das pernas vem como `Same person transfer` (até 1 dia de diferença) ou quando as duas são transferências do mesmo dia.

Cada lançamento casa uma vez só. Um estorno no cartão não é pagamento e não esconde gasto.

Compras no cartão contam. Um **estorno no cartão não abate** o gasto do mês nem da categoria, como no Wallet, que só soma saídas. O estorno abate apenas a fatura aberta (abaixo). Transações sem categoria ficam numa entrada só, "Sem categoria".

## Fatura aberta por ciclo (T06)

A Pluggy só entrega faturas fechadas, então a fatura em andamento é estimada a partir da última fatura **não aberta** do cartão (status diferente de `Open`, pago ou não):

- o ciclo começa no dia seguinte ao fechamento dessa fatura; o fechamento estimado e o vencimento estimado são o fechamento e o vencimento dela mais um mês (dia limitado ao fim do mês, 31/01 vira 28/02);
- **compra no dia do fechamento**: em geral ela chega ao banco depois que a fatura fechou, então entra na fatura **aberta**. Fica na fechada quando a Pluggy a liga a ela (`billId`) ou quando as contas mostram isso: os lançamentos do ciclo com ela somam exatamente o total da fechada, ou o saldo do cartão, tirada a fechada, bate com a aberta sem ela. Parcela a partir da segunda não foi comprada naquele dia e fica na fechada. Transação pendente não prova nada: os bancos deixam pendente o que já foi faturado;
- sem data de fechamento, usa-se o vencimento menos 7 dias; fechamento em fim de semana é mantido como veio;
- o total é a soma das compras do cartão com data entre o início do ciclo e hoje, **menos** estornos (pagamentos da fatura anterior ficam de fora), **mais as parcelas previstas**: para cada compra parcelada da última fatura fechada que ainda não terminou, a parcela seguinte entra pelo valor da anterior enquanto não for lançada (`CardBillCycles.Forecast`, em `CardBillForecast.cs`). A parcela lançada no ciclo substitui a prevista (mesma data de compra e mesmo plano), nunca as duas;
- de cada lançamento do cartão guarda-se o `creditCardMetadata` da Pluggy: `billId`, data da compra, número e total de parcelas (`CardTransactionInfo`, sem número de cartão). Sem esses campos, "PARCELA 3/10" ou "PARC 03/10" na descrição dá o número da parcela. Lançamento com `billId` de uma fatura fechada fica nela; sem `billId`, vale a data;
- para ter a fatura anterior inteira, a coleta lê os lançamentos do cartão dos últimos 3 meses (a reconciliação de apagados continua só na janela normal);
- o saldo comprometido do cartão só substitui a soma quando é confiável: leitura completa há menos de 2 dias (`CardSourceAt`), em reais, limite − disponível igual ao saldo, faturas anteriores pagas e o pagamento da última conferido; dele se descontam as parcelas dos meses seguintes. Sem isso, a previsão fica marcada como desatualizada ou usa a soma dos lançamentos;
- as parcelas dos meses seguintes saem somadas (`BillForecast.LaterInstallments`) e separadas pelo mês de vencimento da fatura (`LaterInstallmentsByMonth`), a partir do mês depois da fatura aberta. Cada mês traz só as parcelas já compradas, não o total daquela fatura;
- a fatura estimada aparece em "Próximas faturas" como **estimativa** (sem aviso de vencimento), e os totais são somados por mês de vencimento (`FinanceOverview.BillMonths`);
- cartão sem nenhuma fatura fechada não tem fatura aberta nem próxima;
- a próxima fatura é a de vencimento mais próximo com status `Closed` ou `Overdue`;
- o limite disponível e o limite total vêm da conta do cartão (a Pluggy pode não informar).

## O que o dono corrige

A Pluggy erra a categoria de alguns estabelecimentos e não tem como saber que uma cobrança só volta no ano que vem. O dono diz isso uma vez por estabelecimento, e o Mystats lembra:

- a marcação fica em `finance_payee_rules`: o estabelecimento cifrado (`finance_payee_rules.payee`), a categoria certa (opcional) e se a cobrança é anual. O estabelecimento é o nome do lojista ou, sem ele, a descrição, comparados sem maiúsculas, acentos, números e pontuação (`Payees.Key`);
- a categoria é trocada **na leitura** (`PayeeCategories`), para os gastos passados e os próximos, no app e no MCP. O que a Pluggy mandou continua gravado, e remover a marcação volta ao que era. Uma categoria como "Entre minhas contas" ou "Investimentos" também tira o lançamento do gasto;
- assinatura: o dono diz que é, que não é ou deixa o Mystats decidir, e pode dar um nome, também cifrado (`finance_payee_rules.name`). Veja "O que é assinatura";
- cobrança anual: `finance_recurring` mostra a cadência `annual`, a próxima cobrança um ano depois da última e um doze avos por mês;
- **no app**: Finanças, "Corrigir gastos", ou no calendário de assinaturas da Visão geral, que pergunta sobre o que só parece assinatura. O cartão some enquanto os valores estão ocultos;
- **no servidor**, enquanto o app não usa o banco de lá: `sudo mystats payee-rule` (`Docs/AWS.md`). O MCP continua só de leitura.

## O que é assinatura

O calendário da Visão geral e o `finance_recurring` do MCP usam a mesma lista (`SubscriptionQuery`, `SubscriptionRules`), e nada entra nela por suposição. Cada assinatura tem nome ("Assinatura Netflix") e o motivo (`SubscriptionSource`), nesta ordem:

1. **o dono disse** (`Owner`): vale mais que tudo, e basta uma cobrança. Cobrança anual também entra aqui;
2. **serviço conhecido** (`Service`): o nome está em `KnownServices`. O que só vende plano (Netflix, Spotify) entra na primeira cobrança; o que também vende avulso (Google, Apple) precisa voltar todo mês pelo mesmo valor; conta de operadora precisa voltar todo mês, e o valor pode variar. Uma categoria errada do banco não tira o serviço da lista, mas dinheiro enviado a alguém com o nome de um serviço é só dúvida;
3. **o banco classifica como plano** (`Category`): streaming, internet, academia, e volta todo mês.

O que só volta todo mês pelo mesmo valor fica em `ToConfirm`: a tela pergunta "É assinatura?" e ele não entra no total nem no calendário até o dono responder. Mercado, aluguel, impostos, roupa e afins nem são perguntados.

O dia da cobrança é o que mais se repete. Quando o preço muda e o dia também, é outro plano, e passa a valer o dia novo. A análise de pagamentos recorrentes da Pluggy não é usada: ela também estima, pela frequência e pelo valor.

## Contrato `FinanceOverview` (T06)

Cresceu de forma compatível com a tela da T03: `Cards` (lista de `CardOverview`: conta, instituição, nome, limite, disponível, dívida, `OpenBill` e `NextBill`), `CategorySpending.Label` e `TopExpense.CategoryLabel` (calculados). Nada existente mudou de forma. `CheckingAccounts` (conta, instituição e saldo das contas-correntes) existe só para a carteira da tela de Finanças e fica fora do JSON, para o servidor MCP não passar a mostrar contas no resumo. `FinanceCategories` (em `Mystats.Core.Overview`) traz a tabela de categorias do Wallet em português; categoria desconhecida mostra o texto original e a ausente, "Sem categoria".

## Demonstração (T06)

O `DemoDataGenerator` agora gera categorias com os nomes em inglês da Pluggy, transferências entre contas próprias nos dois sentidos, um pagamento de fatura (duas pernas), um estorno no cartão e compras dentro do ciclo aberto. A fatura futura da demonstração fica `Open` (aparece nos vencimentos) e é ignorada como base do ciclo.

## Limitações conhecidas

- Fatura vencida é gravada como `Paid` (a Pluggy não informa pagamento); o saldo do cartão é a dívida real.
- Um Pix para uma conta própria que não está ligada à Pluggy só é reconhecido pela categoria (da Pluggy ou corrigida pelo dono).
- Um pagamento de fatura sem a categoria certa conta como gasto até o crédito aparecer no cartão, o que pode levar uma coleta.
