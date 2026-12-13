# Guia de uso do DoWar

Jogue no cenário **Brasil** com três ou quatro participantes. Use este guia para explorar o mapa, concluir uma partida, testar o jogo e colocá-lo no ar.

- [Começar a jogar](#começar-a-jogar)
- [Explorar o mapa do Brasil](#explorar-o-mapa-do-brasil)
- [Jogar um turno](#jogar-um-turno)
- [Acompanhar o resultado](#acompanhar-o-resultado)
- [Jogar no celular](#jogar-no-celular)
- [Criar ou entrar em uma sala online](#criar-ou-entrar-em-uma-sala-online)
- [Rodar localmente](#rodar-localmente)
- [Testar](#testar)
- [Publicar em um servidor](#publicar-em-um-servidor)
- [Enviar alterações ao GitHub](#enviar-alterações-ao-github)

As 27 capturas foram feitas durante os testes no Chromium. Os nomes, resultados de dados e códigos de sala são exemplos da execução registrada no commit [`e708ccc`](https://github.com/RondineleG/DoWar/commit/e708ccc).

## Começar a jogar

Ao abrir o DoWar, o jogo inicia uma partida rápida contra bots. Use **Nova partida** para mudar o modo, escolher três ou quatro participantes e preencher os nomes.

| Modo | Como funciona |
| --- | --- |
| Contra bots | Você disputa a partida contra jogadores automáticos. |
| Hot-seat | As pessoas compartilham o mesmo dispositivo e jogam uma de cada vez. |
| Misto | Parte das vagas é humana e parte é ocupada por bots no mesmo dispositivo. |
| Online | Cada pessoa usa seu navegador e entra na sala pelo código do anfitrião. |

![Configuração de uma partida hot-seat com três participantes](imagens/guia/04-configuracao.png)

No **hot-seat**, entregue o dispositivo à pessoa indicada e só então clique em **Assumir turno**. Abra **Missão secreta** para ver sua condição de vitória. O painel volta a ficar oculto na troca de pessoa.

![Tela pedindo que o dispositivo seja entregue à próxima pessoa](imagens/guia/05-passagem.png)

![Cartão com a missão secreta da pessoa que assumiu o turno](imagens/guia/06-missao.png)

## Explorar o mapa do Brasil

- **Mapa** mostra os 26 estados e o Distrito Federal. Selecione uma UF para ver quem a controla, sua guarnição e seu abastecimento. A cor e o símbolo identificam a facção, e o número indica as tropas.
- **Estados e DF** lista as 27 UFs por região. Você pode selecionar uma UF pela lista para usar os mesmos controles do turno.
- **Cidades** lista as 49 cidades com mais de 500 mil habitantes nas estimativas do IBGE de 2026. Selecionar uma cidade abre a UF correspondente. O losango identifica um dos dez polos logísticos.

O controle é por UF. Um território abastecido contém um polo sob seu controle ou está ligado a um polo próprio por uma sequência de UFs também controladas por você. As ações de combate e movimento usam as divisas entre UFs.

![Tabuleiro brasileiro com as UFs, as facções e o painel de reforços](imagens/guia/01-mapa-brasil.png)

![Lista dos estados e do Distrito Federal agrupados pelas cinco regiões](imagens/guia/02-estados.png)

![Lista de cidades com população, UF e indicação de polo logístico](imagens/guia/03-cidades.png)

## Jogar um turno

### Distribuir reforços

1. Selecione uma UF controlada pela sua facção.
2. Ajuste a quantidade nos botões **−** e **+** e clique em **Reforçar**.
3. Distribua todo o saldo. O jogo libera a fase **Operações** quando os reforços terminam.

Você começa com duas tropas de reforço e ganha uma adicional a cada quatro UFs abastecidas, até duas adicionais. Ao selecionar uma UF adversária, **Reforçar** fica desabilitado.

![Seleção de uma UF adversária com o botão Reforçar desabilitado](imagens/guia/07-reforco-bloqueado.png)

![Seleção de uma UF própria com quantidade de tropas e botão Reforçar habilitado](imagens/guia/08-reforco-valido.png)

### Mover tropas

1. Selecione a UF de origem. Use **Usar como origem** para alterar a origem quando a opção aparecer.
2. Selecione uma UF vizinha da sua facção.
3. Ajuste a quantidade e clique em **Mover**. Preserve pelo menos uma tropa na origem.

O movimento consome uma das três operações disponíveis no turno. O registro mostra a transferência depois de confirmada.

![Operação de movimento entre Rondônia e Mato Grosso](imagens/guia/09-operacoes-movimento.png)

![Registro da transferência de uma tropa para Mato Grosso](imagens/guia/09b-movimento-confirmado.png)

### Atacar e conquistar

1. Selecione uma UF própria com tropas disponíveis e uma UF vizinha de outra facção.
2. Escolha de uma a três tropas para atacar e preserve pelo menos uma na origem.
3. Clique em **Atacar** e consulte os totais no registro. Cada lado rola um dado. O ataque soma as tropas comprometidas e a defesa soma até três tropas da guarnição. A defesa vence o empate.

A facção que perde a rolagem perde uma tropa. Ao remover a última tropa da defesa, as tropas comprometidas ocupam a UF e a posse muda no mapa. Cada ataque consome uma operação.

![Origem selecionada e alvo adversário com o botão Atacar disponível](imagens/guia/10-ataque.png)

![Registro do ataque com os totais de ataque e defesa](imagens/guia/10b-dados.png)

![Mapa após a conquista do Amazonas](imagens/guia/12-conquista.png)

![Registro da rolagem e da conquista do Amazonas](imagens/guia/12b-conquista-registro.png)

### Encerrar e passar o turno

Use **Encerrar turno** quando terminar suas operações. Você pode encerrar antes de gastar as três ações. Com saldo zero, o painel mantém a opção de encerrar.

- Em **hot-seat**, passe o dispositivo à próxima pessoa.
- Contra **bots**, aguarde os turnos automáticos. O painel indica quando chegar sua vez.

![Painel de operações com saldo zero e opção de encerrar o turno](imagens/guia/13-encerrar-turno.png)

![Tela de passagem do dispositivo ao próximo jogador](imagens/guia/11-proximo-jogador.png)

![Indicação de turno controlado pelo bot](imagens/guia/22-bot.png)

## Acompanhar o resultado

A missão secreta é avaliada no fim do seu turno. O jogo revela a missão se você vencer por cumpri-la. A partida também termina quando sobra uma única facção ou quando a 12ª rodada acaba sem vencedor. Use **Ver tabuleiro** para consultar o mapa final ou **Jogar novamente** para abrir a configuração de outra partida. [Condições das quatro missões](../README.md#cenário-brasil)

![Resultado de vitória por missão na quinta rodada](imagens/guia/14-resultado.png)

![Tabuleiro depois de fechar a tela de resultado](imagens/guia/15-tabuleiro-final.png)

![Tela de empate após a décima segunda rodada](imagens/guia/23-empate.png)

## Jogar no celular

Toque em uma UF no mapa ou selecione-a em **Estados e DF**. O painel de ações fica abaixo do mapa. O jogo usa a versão HTML/CSS do mapa quando o navegador está sem WebGL 2. A seleção, o turno e as regras continuam disponíveis nessa versão.

![Mapa do Brasil na tela móvel sem WebGL](imagens/guia/16-mobile-sem-webgl.png)

![Distrito Federal selecionado no mapa móvel após usar a lista](imagens/guia/17-mobile-selecao.png)

## Criar ou entrar em uma sala online

1. Abra **Online**. O anfitrião escolhe **Criar sala**, informa seu nome e define o número de vagas.
2. O anfitrião compartilha o código. A outra pessoa abre a mesma instalação do DoWar, escolhe **Entrar na sala** e informa nome e código.
3. Depois que pelo menos duas pessoas entrarem, o anfitrião clica em **Iniciar partida**. Bots preenchem as vagas livres.
4. Cada jogador usa sua própria aba. Se precisar recarregar, mantenha a aba e volte à mesma URL para que a sessão possa ser recuperada. A jogada anterior continua no registro.

Durante a partida online, o painel mostra o relógio do turno. Após uma queda, a vaga fica reservada por dois minutos. Um bot pode concluir um turno expirado e passa a ocupar a vaga em definitivo quando a reserva acaba.

![Sala online após a entrada do convidado e antes do início](imagens/guia/18-online-lobby.png)

![A segunda sessão recebeu no registro o reforço feito na outra sessão](imagens/guia/19-online-sincronizado.png)

![A segunda sessão voltou à mesma sala após recarregar a aba](imagens/guia/20-online-reconectado.png)

![A sessão reconectada recebeu seu próprio turno](imagens/guia/21-online-proximo-turno.png)

## Rodar localmente

Instale Git, o SDK .NET 10 e uma versão LTS do Node.js com npm. Os exemplos a seguir usam Bash.

~~~bash
git clone https://github.com/RondineleG/DoWar.git
cd DoWar

npm --prefix src/Presentations/DoWar.Ui/Atlas ci
npm --prefix src/Presentations/DoWar.Ui/Atlas run build
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Presentations/DoWar.Api -- --urls http://127.0.0.1:3000
~~~

Abra [http://127.0.0.1:3000](http://127.0.0.1:3000). O projeto `DoWar.Api` serve a interface e as salas. O build do Atlas gera o módulo WebGL usado pela interface. Rode-o também depois de editar o renderizador em `src/Presentations/DoWar.Ui/Atlas`.

## Testar

### Suítes automatizadas

Mantenha o servidor local aberto. Em outro terminal, na raiz do repositório:

~~~bash
dotnet build DoWar.slnx
dotnet run --project test/DoWar.Core.Tests

npm --prefix test/DoWar.Browser.Tests ci
npm --prefix test/DoWar.Browser.Tests exec -- playwright install chromium
DOWAR_URL=http://127.0.0.1:3000/ npm --prefix test/DoWar.Browser.Tests test
npm --prefix test/DoWar.Browser.Tests run test:api
~~~

| Verificação | Cobertura |
| --- | --- |
| Motor de regras | Mapa, turnos, privacidade, empate e 100 partidas simuladas com bots. |
| Playwright | WebGL, seleção, combate, turno do bot, hot-seat móvel sem WebGL, empate e reconexão online. |
| API | Acesso por vaga, início pelo anfitrião, comandos repetidos ou desatualizados, reinício do servidor e recuperação de salas. |

O teste da API inicia seu próprio servidor na porta 3002 e usa um diretório temporário para as salas. Se a porta estiver ocupada, execute com `DOWAR_TEST_PORT=3003`. Se já tiver Chromium instalado, você pode pular a instalação do navegador do Playwright e informar seu caminho em `DOWAR_CHROMIUM`.

### Roteiro manual

1. Confirme que o mapa abre, **Estados e DF** lista 27 UFs, e **Cidades** lista 49 cidades. Selecione **Brasília** e confira a seleção do **Distrito Federal**.
2. Em hot-seat, confira que a missão aparece só depois de assumir o dispositivo. Tente reforçar uma UF inimiga e depois reforce uma própria.
3. Mova tropas entre UFs próprias e faça um ataque. Confira no registro a transferência, os dados e a mudança de posse quando houver conquista.
4. Termine uma partida e confira o resultado. Em um teste sem vencedor, confirme o empate no fim da 12ª rodada.
5. Em duas sessões separadas, entre na mesma sala. Faça um reforço, confira se aparece para a outra pessoa, recarregue a segunda sessão e verifique se ela volta à sala com o registro preservado.
6. Abra o jogo em tela estreita e selecione uma UF pela lista. A suíte Playwright também cobre a alternativa com WebGL desativado.

### Falha visual registrada na bateria E2E

Ao abrir uma partida e olhar a coluna da rodada no registro, o commit testado mostra `R@entry.Round.ToString("00")` onde deveria mostrar `R01`. Na execução registrada, o restante do fluxo de jogo seguiu normalmente.

![Registro de eventos com a expressão de formatação exibida no lugar de R01](imagens/guia/24-indicador-rodada.png)

## Publicar em um servidor

### Gerar o pacote Release

Na raiz do repositório, compile o Atlas e publique o host ASP.NET Core que entrega o jogo web e o multiplayer.

~~~bash
npm --prefix src/Presentations/DoWar.Ui/Atlas ci
npm --prefix src/Presentations/DoWar.Ui/Atlas run build
dotnet publish src/Presentations/DoWar.Api -c Release
~~~

O pacote fica em `src/Presentations/DoWar.Api/bin/Release/net10.0/publish/`. Transfira o diretório inteiro para um servidor com o runtime ASP.NET Core 10. Na implantação do pacote, execute a DLL a partir do diretório que contém o `wwwroot`.

### Executar o pacote

Para conferir o Release na máquina em que você compilou, encerre o servidor de desenvolvimento se ele estiver usando a porta 3000. O exemplo mantém os dados fora da pasta do pacote.

~~~bash
dowar_rooms="$HOME/.local/share/dowar/rooms"
mkdir -p "$dowar_rooms"

(
  cd src/Presentations/DoWar.Api/bin/Release/net10.0/publish
  ASPNETCORE_ENVIRONMENT=Production DoWar__RoomPath="$dowar_rooms" \
    dotnet DoWar.Api.dll --urls http://127.0.0.1:3000
)
~~~

Em um servidor, rode o mesmo processo apontando `DoWar__RoomPath` para um diretório persistente com permissão de escrita. Mantenha uma instância do DoWar por diretório. Para servir externamente, configure o endereço HTTPS do host e encaminhe as requisições para o processo ASP.NET Core, incluindo o endpoint SignalR `/room-updates`. Se a plataforma encaminhar tráfego de fora do contêiner ou do processo, use o endereço de escuta e a porta fornecidos por ela.

Abra a URL do servidor e teste o mapa, a criação de uma sala e a entrada em um segundo navegador. Se for testar uma atualização em uma instalação existente, confira também a retomada de uma sala após reiniciar o processo.

## Enviar alterações ao GitHub

O repositório remoto é [RondineleG/DoWar](https://github.com/RondineleG/DoWar). Para contribuir, crie uma branch a partir da `main`, examine as alterações e envie a branch. O exemplo versiona uma atualização do guia, das imagens e do link no README.

~~~bash
git switch main
git pull --ff-only origin main
git switch -c docs/atualizar-guia

git status --short
git add README.md docs/guia-de-uso.md docs/imagens/guia/
git diff --cached --check
git commit -m "Atualiza guia de uso do DoWar"
git push -u origin docs/atualizar-guia
~~~

Depois do push, abra um pull request no GitHub apontando para `main`. Ao enviar mudanças no jogo, selecione os arquivos correspondentes e registre na descrição os testes executados. O GitHub hospeda o código e o guia. A URL para jogar online vem da [instalação do pacote Release em um servidor](#publicar-em-um-servidor).
