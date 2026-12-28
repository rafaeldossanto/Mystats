# Símbolos das assinaturas

O calendário de assinaturas mostra o símbolo de cada serviço conhecido nas cores dele. O repositório não guarda nenhuma imagem: os símbolos são traços e gradientes em código, em `src/Mystats.App/Formatting/SubscriptionSymbols.cs`, desenhados por `Controls/SubscriptionIcon`. As cores do fundo e os tamanhos foram adaptados.

As marcas pertencem aos seus donos. Os símbolos aparecem só para identificar o serviço; o Mystats não tem ligação com nenhum deles.

## De onde vêm os desenhos

| Origem | Licença | Serviços |
| --- | --- | --- |
| [Simple Icons](https://github.com/simple-icons/simple-icons) | CC0 1.0 | Apple, ChatGPT, Claude, Crunchyroll, Cursor, Discord, Dropbox, GitHub, Google AI, iCloud, Paramount+, Perplexity, PlayStation, Strava, Twitch, X |
| [gilbarbara/logos](https://github.com/gilbarbara/logos) | CC0 1.0 | Figma, Google, Netflix, Notion, Spotify, YouTube |
| [Wikimedia Commons](https://commons.wikimedia.org) | Domínio público | Claro, Globoplay, HBO Max, Smart Fit, TIM, Vivo |
| [selfh.st/icons](https://github.com/selfhst/icons) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Adobe, Amazon Prime, Deezer, Duolingo, Google One, Microsoft 365 |
| [custom-brand-icons](https://github.com/elax46/custom-brand-icons) | MIT | Disney+ |
| [Lineicons](https://github.com/LineiconsHQ/Lineicons) | MIT | Canva |

O Wellhub, o TotalPass, a Oi, a SKY, a Starlink e os provedores Algar, Brisanet, Desktop, Unifique e Vero ainda não têm símbolo aqui e usam a inicial, como qualquer serviço que o app não conhece.

## Avisos da licença MIT

custom-brand-icons: Copyright (c) 2026. Lineicons: Copyright (c) 2023 Lineicons.

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Para acrescentar um serviço

1. Ponha o nome e as palavras do extrato em `KnownServices` (`src/Mystats.Core/Overview/Subscriptions.cs`).
2. Ponha as cores do fundo, a parte que o símbolo ocupa e os traços em `SubscriptionSymbols`, com o mesmo id, só de uma fonte com licença livre.
3. Acrescente a origem na tabela acima. Um teste confere que todo serviço tem um visual e que o símbolo fica no meio do fundo.
