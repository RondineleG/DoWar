# DoWar

Jogo de estratégia territorial por turnos com objetivos secretos. Os jogadores disputam rotas e depósitos para abastecer seus territórios, posicionar reforços e cumprir uma missão. A primeira versão será jogável no navegador, em computador e celular.

## Rodar o jogo

Requer o SDK .NET 10 e Node.js com npm. A partir da raiz do repositório:

```sh
npm --prefix src/Presentations/DoWar.Ui/Atlas ci
npm --prefix src/Presentations/DoWar.Ui/Atlas run build
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Presentations/DoWar.Api --urls http://localhost:3000
```

Abra `http://localhost:3000`. O tabuleiro abre em uma partida local contra bots. Use **Nova partida** para configurar bots ou hot-seat. Em **Online**, o anfitrião cria uma sala, compartilha o código e inicia quando pelo menos mais uma pessoa entrar. Vagas livres passam para bots. A sessão da aba é recuperada ao recarregar a página.

O servidor guarda cada sala em `App_Data/rooms` por padrão. Defina `DoWar__RoomPath` para usar um diretório persistente. O armazenamento da beta requer uma única instância ASP.NET Core por diretório. Para servir apenas partidas locais, também é possível executar ou publicar `DoWar.Web` separadamente.

### Verificar

```sh
dotnet build
dotnet run --project test/DoWar.Core.Tests
npm --prefix test/DoWar.Browser.Tests ci
npm --prefix test/DoWar.Browser.Tests exec -- playwright install chromium
npm --prefix test/DoWar.Browser.Tests test
npm --prefix test/DoWar.Browser.Tests run test:api
```

O teste do navegador usa o servidor local na porta 3000. Use `DOWAR_URL` para outra URL de teste e `DOWAR_CHROMIUM` para um Chromium já instalado. O plano de MAUI permanece descrito abaixo para a etapa do app.

## Entregas

| Etapa | Entrega |
| --- | --- |
| Protótipo web | Uma partida completa para três ou quatro pessoas no mesmo navegador, com tela de passagem de turno para proteger a missão de cada pessoa. |
| MVP web | Um mapa, um nível de bot, partida rápida contra bots e partidas locais com humanos e bots. Interface responsiva, ajuda durante a partida e tela de resultado. |
| Beta online | Salas privadas por código, participantes humanos e bots, servidor autoritativo, sincronização e reconexão. |
| App | .NET MAUI Blazor Hybrid para Android e iOS, hospedando a mesma interface Razor e usando o mesmo motor nas partidas locais. |

A meta inicial é uma sessão de 30 a 60 minutos. Cinco ou seis jogadores, novos mapas, campanha e salas públicas ficam para depois de validar as partidas locais e a beta online.

## Arquitetura

O DoWar segue a organização do Gambs.Template em .NET 10, com contratos separados, hosts pequenos e uma Razor Class Library para a interface compartilhada. O backend online segue o padrão de monólito modular quando houver mais de um módulo. [README do Gambs.Template][gambs] · [Guia de arquitetura][guide]

| Projeto | Responsabilidade |
| --- | --- |
| `DoWar.Core` | Regras em C#, estado interno, sorteio, turnos, abastecimento, combate e condições de vitória. Dependências compatíveis com navegador, servidor e MAUI. |
| `DoWar.Game.Contracts` | Comandos, resultados, visão da partida por jogador e contrato de sessão, sem dependências específicas de host. |
| `DoWar.Client.Local` | Executa o Core localmente, converte o estado para a visão do jogador e coordena as ações de bots. Pode ser usado pela web e pelo app. |
| `DoWar.Ui` | Razor Class Library com páginas, componentes, tema, arquivos do mapa, renderização e interop JavaScript. Consome o contrato de sessão. |
| `DoWar.Web` | Host Blazor WebAssembly, composição de serviços e configuração de hospedagem. Publicação estática na fase local, sem API ou banco para iniciar a partida. |
| `DoWar.Api` | Host ASP.NET Core com Minimal APIs para salas, SignalR para avisos de revisão e persistência das partidas online. |
| `DoWar.Mobile` | Futuro host MAUI Blazor Hybrid com `BlazorWebView`, serviços da plataforma, configuração e ciclo de vida do app. |

A solução inclui os cinco projetos locais, o servidor online e testes do Core. O host escolhe a implementação de `IGameSession`: a sessão local executa uma jogada no Core e a sessão remota envia o mesmo comando para o servidor e recebe a visão autorizada. O cliente sincroniza a sala ao receber um aviso do SignalR e verifica o estado periodicamente para tolerar quedas da conexão em tempo real. A interface envia ações como `PlaceReinforcements`, `Attack`, `Move` e `EndTurn`. O Core valida cada ação e cada fase. Animações representam o resultado da jogada que o motor já resolveu.

A versão web local pode ser publicada como arquivos estáticos. Se houver rotas navegáveis, o host deve servir a entrada do Blazor ao abrir ou recarregar um endereço interno. O protótipo mantém a partida na aba. Salvamento, retomada após recarregar e instalação como PWA são decisões posteriores.

## Interface compartilhada

O Gambs.Template usa `tokens.css`, `base.css`, `components.css` e `app.css`, com navegação lateral no desktop, navegação inferior no celular, temas claro e escuro e suporte às áreas seguras da tela. O DoWar aproveita a organização de tokens, as convenções de layout e os padrões de componentes, com paleta, tipografia e identidade próprias para o jogo. [Tokens de referência][gambs-tokens] · [Estrutura da UI compartilhada][gambs-ui]

| Componente Razor | Função |
| --- | --- |
| `GameBoard` | Compõe o mapa, o painel de território e os controles. Mantém a seleção e a intenção de jogada em C#. |
| `MapView` | Mostra territórios, rotas, tropas e depósitos, e relata a seleção de um território pelo seu identificador. |
| `TurnBar` e `ActionPanel` | Mostram a fase, as ações disponíveis e os controles para reforçar, atacar, mover ou encerrar. |
| `ObjectiveCard` e `TurnHandoff` | Mostram a missão da vaga ativa e ocultam o painel privado durante a passagem de turno. |
| `EventLog` e `MatchResult` | Mostram o resultado de ações, conquistas, eliminações e o motivo do fim da partida. |

Na partida, o mapa é a área principal. No desktop, os detalhes ficam ao lado. No celular, um painel inferior abre os detalhes e as ações do território selecionado. Cor e forma identificam cada facção. A lista HTML de territórios permite consultar tropas, rotas e executar ações por teclado, leitor de tela ou toque.

## Mapa e WebGL

**O mapa usa Three.js com WebGL 2** quando o navegador oferece aceleração gráfica. A versão web inclui um mapa plano de 24 territórios com câmera ortográfica, seleção por toque ou mouse, zoom e deslocamento de câmera. O `WebGLRenderer` atual do Three.js requer WebGL 2. [Implementação de referência do Three.js][three]

- O Core guarda o grafo de regiões e rotas, incluindo vizinhanças, posse e tropas. Um arquivo visual usa os mesmos IDs para descrever geometrias, rótulos e posições. Tanto o mapa WebGL quanto a alternativa HTML/2D usam a mesma seleção e as mesmas ações da interface.
- A Razor Class Library distribui o módulo JS e os assets junto da aplicação. O interop cria e encerra a cena, envia atualizações de estado visual e devolve o ID selecionado. Câmera, animações e detecção de clique ficam no JS, que libera o canvas e os recursos gráficos ao sair da tela.
- Validar abertura, seleção de territórios, toque e zoom em Chromium, Firefox e Safari, incluindo um telefone Android e um iPhone. Testar também abertura sem WebGL 2 e perda de contexto. O modo HTML/2D deve permitir concluir a mesma partida quando a aceleração gráfica estiver indisponível.
- Validar o mesmo componente no Android System WebView e no WKWebView em um teste curto de MAUI antes de confirmar Three.js como renderizador padrão do app. O resultado desse teste orienta a configuração do app, e o MVP web pode avançar pela interface compartilhada.

## Regras do primeiro protótipo

Os números abaixo são hipóteses de jogo para validar nas primeiras partidas.

1. **Preparar.** O mapa tem 24 territórios, quatro regiões de seis territórios e dois depósitos fixos por região. Cada território começa com duas tropas. Cada pessoa recebe oito territórios em mesas de três ou seis em mesas de quatro. Os depósitos são distribuídos em `3/3/2` ou `2/2/2/2`, com sorteio da ordem e uma missão distinta por participante. O grafo é conectado e bidirecional, e cada região é conectada pelas próprias rotas.
2. **Reforçar.** Um território está abastecido se pertence ao jogador e contém um depósito ou tem um caminho pela sua rede de territórios até um depósito próprio. Cada jogador recebe duas tropas, mais uma a cada quatro territórios abastecidos, com acréscimo máximo de duas. Calcula-se o total ao abrir o turno, e o jogador distribui todas as tropas nos territórios que controla antes de operar.
3. **Operar.** Cada turno dá até três ações, divididas entre ataques e movimentos na ordem que o jogador escolher. Um movimento transfere tropas para um vizinho próprio, deixando pelo menos uma na origem. As tropas movidas podem ser usadas nas ações seguintes.
4. **Atacar.** O jogador escolhe um vizinho inimigo e compromete de uma a três tropas, deixando uma na origem. Cada lado rola um dado de seis faces. O atacante soma a quantidade comprometida. O defensor soma o número da guarnição, limitado a três. Se o atacante vencer, a defesa perde uma tropa. Se a defesa vencer ou empatar, a origem perde uma tropa. Ao eliminar a guarnição, as tropas comprometidas ocupam o território na mesma resolução, e o abastecimento é atualizado.
5. **Encerrar.** Quem perde o último território é eliminado. O último participante ativo vence imediatamente. A missão do jogador ativo é avaliada ao fim do seu turno. Se for cumprida, ela é revelada e a partida termina. Uma rodada termina quando todos que a começaram já jogaram ou foram eliminados. Se a 12ª rodada terminar sem vencedor, a partida empata.

| Missão | Condição ao encerrar o turno |
| --- | --- |
| Expansão conectada | Controlar pelo menos 12 territórios, dos quais pelo menos 9 estão abastecidos. |
| Domínio regional | Controlar uma região inteira e pelo menos 4 territórios abastecidos fora dela. |
| Rede de depósitos | Controlar 5 depósitos em uma única rede de territórios próprios. |
| Presença distribuída | Ter pelo menos 3 territórios abastecidos em cada uma de três regiões e controlar pelo menos 4 depósitos no total. |

Os bots escolhem ações legais a partir da visão da própria vaga, com acesso à própria missão e ao estado público. Testes do Core usam sementes reproduzíveis. A primeira versão usa cartas digitais de missão. Troca de cartas e recompensas por conquista podem ser avaliadas após os testes de ritmo e equilíbrio.

## Multiplayer e MAUI

- A API cria a sala e vincula a sessão a uma vaga autorizada. O servidor serializa os comandos de cada partida, valida a versão esperada do estado e aplica cada ID de comando uma vez. O Core resolve as rolagens no servidor. A versão do estado, o resultado e o ID do comando são persistidos juntos antes da confirmação.
- Cada vaga recebe apenas sua visão da partida. O servidor fornece snapshots filtrados e numerados. Os avisos de mudança do SignalR levam o cliente a consultar o snapshot mais recente. Testar comando repetido, atualização perdida, reinício do servidor e tentativa de leitura de missão de outra vaga.
- A beta online reserva a vaga por dois minutos após uma queda e usa 90 segundos por turno. Ao expirar o turno durante a ausência, um bot conclui aquele turno. Dentro da reserva, o jogador volta imediatamente se o bot ainda não assumiu o turno, ou no turno próprio seguinte. Após a reserva, o bot mantém a vaga. Se o turno expirar com o jogador presente, o servidor aloca reforços pendentes em ordem fixa e encerra o turno.
- O app MAUI usa a mesma RCL, os mesmos arquivos do mapa e o mesmo contrato de sessão. A execução de C# é feita pelo próprio host MAUI, e os componentes HTML e o mapa são renderizados dentro do WebView. O host lida com voltar, pausa e retomada, áreas seguras e armazenamento protegido. Quando contas forem introduzidas, o Gambs.Template oferece como referência cookie `HttpOnly` na web e token bearer com renovação no `SecureStorage` no app. [Hosts de referência][gambs]

## Marcos de implementação

1. **Ciclo local no navegador.** Criar o grafo e os projetos .NET, implementar as transições e ligar a RCL ao Blazor WebAssembly. Concluir uma partida em hot-seat, da preparação ao resultado. Cobrir por teste abastecimento, saldo de ações, empate no combate, ocupação e encerramento.
2. **Mapa interativo.** Fazer o teste com Three.js/WebGL 2 sobre o mesmo estado visual. Validar seleção, zoom, legibilidade no celular e conclusão da partida com a alternativa HTML/2D.
3. **MVP com bot.** Concluir uma partida local contra bots e executar 100 simulações com sementes registradas a cada mudança nas regras. Conduzir pelo menos oito partidas humanas em mesas de três e quatro e registrar duração, rodadas, missões vencedoras, empates e dúvidas de interface.
4. **Beta online.** Entregar salas privadas com reconexão e testar retomada após reinício, comandos repetidos e visibilidade das missões. A mesma interface Razor deve funcionar com a sessão local e com a remota.
5. **App MAUI.** Hospedar o fluxo de partida já existente no Android e no iOS. Verificar toque, desempenho do WebView, pausa e retomada, navegação de volta e reconexão.

[gambs]: https://github.com/RondineleG/Gambs.Template#frontend-one-ui-web-and-mobile
[guide]: https://github.com/RondineleG/Gambs.Template/blob/main/GUIDE.md
[gambs-tokens]: https://github.com/RondineleG/Gambs.Template/blob/main/src/Presentations/Gambs.Ui/wwwroot/css/tokens.css
[gambs-ui]: https://github.com/RondineleG/Gambs.Template/blob/main/src/Presentations/Gambs.Ui/Gambs.Ui.csproj
[three]: https://github.com/mrdoob/three.js/blob/dev/src/renderers/WebGLRenderer.js
