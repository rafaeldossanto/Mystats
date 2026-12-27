# Pagamento de faturas pelo Asaas

A Carteira (Finanças, Carteira) nasce como simulação. Com uma chave do [Asaas](https://www.asaas.com) guardada em Configurações, ela paga a fatura **de verdade**, por Pix ou boleto, com o saldo da sua conta no Asaas.

## Preparar, uma vez

1. Crie a conta no Asaas e espere a aprovação.
2. No site do Asaas, abra **Integrações → Chaves de API** (só usuário administrador, só pelo site) e crie uma chave com apenas estas permissões:

   | Permissão | Para quê |
   |---|---|
   | `FINANCIAL_TRANSACTION:READ` | ler o saldo |
   | `PIX_QR_CODE:READ` | ver quem recebe e quanto, antes de pagar |
   | `PIX_TRANSACTION:WRITE` e `:READ` | pagar o Pix e acompanhar |
   | `BILL:WRITE` e `:READ` | simular, pagar o boleto e acompanhar |

3. O Asaas mostra a chave uma vez. Cole em **Mystats → Configurações → Finanças → Pagar faturas pelo Asaas**. O app confere a chave lendo o saldo e a guarda no cofre deste PC.
4. Ponha saldo na conta do Asaas (um Pix do seu banco para ela). É esse saldo que paga: o app não movimenta o dinheiro dos outros bancos.

Para experimentar sem dinheiro, crie uma conta no [ambiente de testes](https://sandbox.asaas.com) e use a chave dela (`$aact_hmlg_`). A barra da Carteira diz "Teste do Asaas: nada é pago", e um pagamento de teste nunca conta como pagamento da fatura real.

O Asaas desativa a chave que fica 3 meses sem uso. Abrir a Carteira já conta como uso.

## Pagar uma fatura

Só a fatura **fechada** pode ser paga. A aberta ainda recebe compras e o vencimento dela é uma estimativa; o botão aparece quando ela fecha e a Pluggy a entrega.

1. Em **Carteira**, puxe o cartão e clique em **Pagar**.
2. No app do banco do cartão, copie o **Pix copia e cola** ou a **linha digitável** da fatura e cole. A Pluggy não entrega esse código, então ele sempre vem de você.
3. Confira quem recebe, o valor, a tarifa e os avisos (valor diferente da fatura, boleto já pago, saldo que falta, pagamento que só sai outro dia).
4. Clique em **Pagar R$ … agora**. Só este botão movimenta dinheiro, e ele fica desligado enquanto os valores estão escondidos.

O cartão passa a dizer como está o pagamento: **Processando**, **Falta autorizar** (o Asaas pode pedir a sua autorização no app ou no site dele), **Conferir** ou **Pago**.

### "Conferir": quando o Asaas não responde

Se a internet cai depois do envio, ninguém sabe se o dinheiro saiu. O app não tenta de novo sozinho e a fatura fica presa até haver certeza. **Conferir agora** procura o pagamento no Asaas. Se ele não aparecer, olhe o extrato no app do Asaas e, só se não estiver lá, clique em **Não saiu, liberar**.

## Como funciona

- **A chave fica só no cofre deste PC** (`IPaymentKeyStore`, entrada `AsaasKey`). Não é um `SecretKey`: não vem de variável de ambiente e o `seed-secrets` não a copia. Nada no servidor paga: só o app chama `AddMystatsPayments`.
- **Camadas:** `PaymentCodes` (Core) lê o código colado e confere os dígitos verificadores; `BillPaymentService` (Core) tem as regras; `AsaasClient` e `AsaasPayer` (`Mystats.Sources.Finance/Asaas`) falam com a API; `BillPaymentRepository` (Data) guarda; `PaymentSheetViewModel` (App) é a tela.
- **Uma fatura nunca é paga duas vezes pelo app:**
  - o pagamento é anotado em `finance_payments` **antes** de ser enviado; sem banco de dados, nada é enviado;
  - o índice único `billKey` (tipo de conta, cartão e vencimento) aceita outro pagamento só quando o anterior com certeza não levou dinheiro (`Failed`, `Cancelled`, `Refunded`);
  - resposta que não veio (tempo esgotado, erro 5xx, 408, 409, resposta estranha) vira `Unknown`, nunca "não pago". Só uma recusa clara, ou uma conexão que nem chegou a abrir, libera a fatura;
  - um pagamento encontrado como `Sending` depois de reabrir o app vira `Unknown`.
- `finance_payments` guarda cartão, vencimento, valor, estado, id no Asaas e uma referência aleatória. **Não guarda** o código nem quem recebe.
- A referência vai na descrição do Pix e no `externalReference` do boleto. É por ela que o app reencontra um pagamento sem resposta.
- Em modo demonstração a Carteira é sempre simulação, com ou sem chave.
- Nada disso aparece no log. As mensagens do Asaas aparecem só na tela, com os números escondidos junto com os valores.

## Endpoints usados

`GET /v3/finance/balance`, `POST /v3/pix/qrCodes/decode`, `POST /v3/pix/qrCodes/pay`, `GET /v3/pix/transactions[/{id}]`, `POST /v3/bill/simulate`, `POST /v3/bill`, `GET /v3/bill[/{id}]`. Referência: https://docs.asaas.com.

**Ainda não conferido com uma conta de verdade** (escrito a partir da documentação de dezembro de 2026): se a lista de transações Pix devolve a descrição enviada, e quando o Asaas pede autorização para um pagamento feito pela API. O caminho seguro nos dois casos é o mesmo: a fatura fica presa até você conferir.
