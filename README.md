# DoWar

Jogo de estratégia territorial por turnos com objetivos secretos. No cenário **Brasil**, cada estado e o Distrito Federal são territórios disputados. Os jogadores posicionam reforços, controlam polos logísticos e cumprem missões. A versão web roda em computador e celular.

[Guia ilustrado de uso, testes e publicação](docs/guia-de-uso.md)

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

**O mapa usa Three.js com WebGL 2** quando o navegador oferece aceleração gráfica. A versão web inclui um mapa plano das 27 unidades federativas do Brasil com câmera ortográfica, seleção por toque ou mouse, zoom e deslocamento de câmera. O `WebGLRenderer` atual do Three.js requer WebGL 2. [Implementação de referência do Three.js][three]

- O Core guarda o grafo de regiões e rotas, incluindo vizinhanças, posse e tropas. Um arquivo visual usa os mesmos IDs para descrever geometrias, rótulos e posições. Tanto o mapa WebGL quanto a alternativa HTML/2D usam a mesma seleção e as mesmas ações da interface.
- A Razor Class Library distribui o módulo JS e os assets junto da aplicação. O interop cria e encerra a cena, envia atualizações de estado visual e devolve o ID selecionado. Câmera, animações e detecção de clique ficam no JS, que libera o canvas e os recursos gráficos ao sair da tela.
- Validar abertura, seleção de territórios, toque e zoom em Chromium, Firefox e Safari, incluindo um telefone Android e um iPhone. Testar também abertura sem WebGL 2 e perda de contexto. O modo HTML/2D deve permitir concluir a mesma partida quando a aceleração gráfica estiver indisponível.
- Validar o mesmo componente no Android System WebView e no WKWebView em um teste curto de MAUI antes de confirmar Three.js como renderizador padrão do app. O resultado desse teste orienta a configuração do app, e o MVP web pode avançar pela interface compartilhada.

## Cenário Brasil

As 27 unidades federativas seguem as cinco regiões oficiais. Estados vizinhos são ligados por divisa compartilhada na malha do IBGE. O mapa também mostra as **49 cidades acima de 500 mil habitantes** nas estimativas de 2026, incluindo Brasília como referência do Distrito Federal. Abra **Cidades** para ver a população, selecionar o respectivo estado e consultar os polos logísticos. [Malhas do IBGE][ibge-mesh] · [Estimativas da população de 2026][ibge-pop] · [Coordenadas das sedes][ibge-localidades]

Dez cidades funcionam como polos logísticos, dois por região. O abastecimento conta para o estado que controla o polo e sua rede de estados vizinhos. Os demais marcadores identificam cidades dentro do estado.

| Região | Polos logísticos |
| --- | --- |
| Norte | Manaus e Belém |
| Nordeste | Fortaleza e Salvador |
| Sudeste | São Paulo e Rio de Janeiro |
| Sul | Curitiba e Porto Alegre |
| Centro-Oeste | Brasília e Campo Grande |

### Regras

1. **Preparar.** Cada UF começa com duas tropas. Em três participantes, são nove UFs por pessoa. Em quatro, três pessoas recebem sete e uma recebe seis. O sorteio distribui os dez polos em lotes cuja diferença é de no máximo um, sorteia a ordem de turno e entrega uma missão distinta por participante.
2. **Reforçar.** Uma UF está abastecida se o jogador controla um polo dentro dela ou liga a UF a um polo próprio por uma cadeia de UFs sob seu controle. Cada jogador recebe duas tropas, mais uma a cada quatro UFs abastecidas, com acréscimo máximo de duas. O jogador distribui todas as tropas nos territórios que controla antes de operar.
3. **Operar.** Cada turno dá até três ações, divididas entre ataques e movimentos. Um movimento transfere tropas para um vizinho próprio, deixando pelo menos uma na origem. As tropas movidas podem ser usadas nas ações seguintes.
4. **Atacar.** O jogador escolhe um vizinho inimigo e compromete de uma a três tropas, deixando uma na origem. Cada lado rola um dado de seis faces. O atacante soma a quantidade comprometida. O defensor soma a guarnição, limitada a três. Se o atacante vencer, a defesa perde uma tropa. Se a defesa vencer ou empatar, a origem perde uma tropa. Ao eliminar a guarnição, as tropas comprometidas ocupam o território e o abastecimento é atualizado.
5. **Encerrar.** Quem perde a última UF é eliminado. O último participante ativo vence imediatamente. A missão do jogador ativo é avaliada no fim do seu turno e revelada caso ele a cumpra. Se a 12ª rodada terminar sem vencedor, a partida empata.

| Missão | Condição no encerramento do turno |
| --- | --- |
| Expansão nacional | Controlar 14 UFs, com pelo menos 10 abastecidas. |
| Domínio regional | Controlar uma região inteira, pelo menos 11 UFs e 5 UFs abastecidas fora da região dominada. |
| Corredor logístico | Controlar 6 polos em uma única rede de territórios próprios. |
| Presença inter-regional | Controlar 5 polos e abastecer 3 UFs em cada uma de três regiões. |

Os bots escolhem ações legais a partir da visão da própria vaga, com acesso à própria missão e ao estado público. Partidas online já salvas no cenário Arquipélago de Orla são retomadas com o mapa e as regras anteriores.

### Atualizar os dados

O arquivo `Brasil.json` é gerado a partir da malha GeoJSON de UFs, da série municipal de população estimada e do GeoPackage de localidades de 2022. Use o arquivo `BR_localidades_2022.gpkg` extraído do ZIP oficial. Antes de publicar uma atualização, rode os testes do mapa e atualize a versão de regras das novas salas caso as divisas ou os polos mudem. [Consulta da malha][ibge-mesh-api] · [Série de população de 2026][ibge-pop-api] · [GeoPackage de localidades][ibge-gpkg]

```sh
python3 tools/import_brazil.py --mesh ufs.geojson --population pop2026.json \
  --cities BR_localidades_2022.gpkg --year 2026 --output src/Core/DoWar.Core/Maps/Brasil.json
```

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
[ibge-mesh]: https://servicodados.ibge.gov.br/api/docs/malhas?versao=3
[ibge-mesh-api]: https://servicodados.ibge.gov.br/api/v3/malhas/paises/BR?formato=application/vnd.geo%2Bjson&qualidade=intermediaria&intrarregiao=UF
[ibge-pop]: https://ftp.ibge.gov.br/Estimativas_de_Populacao/Estimativas_2026/
[ibge-pop-api]: https://servicodados.ibge.gov.br/api/v3/agregados/6579/periodos/2026/variaveis/9324?localidades=N6%5Ball%5D
[ibge-localidades]: https://geoftp.ibge.gov.br/organizacao_do_territorio/estrutura_territorial/localidades/Localidades_do_Brasil/2022/
[ibge-gpkg]: https://geoftp.ibge.gov.br/organizacao_do_territorio/estrutura_territorial/localidades/Localidades_do_Brasil/2022/Localidades_Brasil_gpkg.zip
[three]: https://github.com/mrdoob/three.js/blob/dev/src/renderers/WebGLRenderer.js
