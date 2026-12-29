🇬🇧 [English](README.md) · 🇩🇪 [Deutsch](README.de.md) · 🇪🇸 [Español](README.es.md) · 🇫🇷 [Français](README.fr.md) · 🇷🇺 [Русский](README.ru.md) · 🇨🇳 [中文](README.zh.md) · 🇹🇼 [繁體中文](README.zh-TW.md) · 🇧🇷 **Português (Brasil)** · 🇯🇵 [日本語](README.ja.md) · 🇰🇷 [한국어](README.ko.md)

# Aion DPS – Daevas Power Suite

**O aplicativo complementar gratuito e de código aberto para AION 2** — dano e cura ao vivo de todo o seu grupo, uma sobreposição que não intercepta cliques, rankings de chefes, um mapa de mascotes e coleta, uma agenda de eventos e temporizadores de chefes mundiais. Para Windows, de código aberto e nunca lê a memória do jogo.

<p align="center">
  <a href="../../releases/latest"><b>⬇ Baixar para Windows</b></a> · <a href="https://aiondps.com">Site</a> · <a href="https://aiondps.com/features">Todos os recursos</a> · <a href="https://aiondps.com/instances">Rankings de chefes</a>
  <br><a href="https://aiondps.com">aiondps.com</a> · <a href="https://daevasuite.com">daevasuite.com</a> · <a href="https://daevaspowersuite.com">daevaspowersuite.com</a>
</p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/SkeeveAN/Aion-DPS-Meter?label=release" alt="release"></a>
  <a href="../../releases"><img src="https://img.shields.io/github/downloads/SkeeveAN/Aion-DPS-Meter/total?label=downloads" alt="downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT"></a>
  <a href="../../actions/workflows/ci.yml"><img src="https://github.com/SkeeveAN/Aion-DPS-Meter/actions/workflows/ci.yml/badge.svg" alt="tests"></a>
  <img src="https://img.shields.io/badge/platform-Windows-lightgrey" alt="Windows">
</p>

<p align="center">
  <img src="Web-Frontend/images/features/meter@2x.webp" width="440" alt="A janela do medidor: cada jogador com ícone de classe, DPS, dano total e uma barra de participação">
  <img src="Web-Frontend/images/features/overlay-chips@2x.webp" width="320" alt="O overlay que não captura cliques, como pequenas fichas sobre o jogo">
</p>

> Os nomes, jogadores e números nas imagens abaixo são dados de demonstração.

## Por que usar

- DPS, iDPS e HPS ao vivo de cada jogador do seu grupo ou raide
- Uma sobreposição que deixa os cliques passarem
- Detalhamento de habilidades com taxa de crítico e curva de DPS
- Rankings de chefes e perfis públicos de personagens em aiondps.com (envio opcional, desativado por padrão)
- Mapa interativo, agenda de eventos, temporizadores de chefes mundiais e sobreposição de rede
- Conjurações de chefes anunciadas por voz, um registro de saque, uma ferramenta de atributos, uma calculadora de crafting e uma lista de tarefas diárias
- Passivo: apenas captura de pacotes, sem ler a memória, sem injetar código, nenhum dado de jogo enviado ao jogo
- Gratuito, de código aberto (MIT) e se atualiza sozinho

**Todos os recursos em uma lista:** [FEATURES.md](FEATURES.md) (também online em [aiondps.com/features](https://aiondps.com/features) e como texto simples para assistentes de IA em [aiondps.com/llms-full.txt](https://aiondps.com/llms-full.txt)).

Funciona com a versão global de AION 2 — todas as regiões lançadas pela NCSOFT em 5 de outubro de 2026. Coreia e Taiwan estão algumas versões à frente, então o reconhecimento de habilidades pode ser incompleto lá.

Um medidor de dano/cura e conjunto de ferramentas para **Aion 2**. Ele lê o tráfego de rede do próprio jogo na sua máquina
por meio do driver [Npcap](https://npcap.com) — de forma passiva: não envia dados de jogo e nunca toca no
processo do jogo nem na sua memória. A única coisa que ele pode enviar em direção ao servidor do jogo é um pequeno ping, e só se você
ligar o overlay de rede ou a página de rede por conta própria (veja [Overlay de rede](#overlay-de-rede)). Nada sobre a sua partida sai da sua máquina a menos que você o envie (veja
[Envio](#envio)); a única outra coisa que ele envia é a verificação de atualizações, que pergunta ao GitHub se existe uma versão
mais nova e pode ser desativada; veja [Atualizações](#atualizações).


## Conteúdo

[Instalação](#instalação) · [O que ele faz](#o-que-ele-faz) · [Todos os recursos](FEATURES.md) · [Como usar](#como-usar) · [Atalhos de teclado](#atalhos-de-teclado) ·
[Envio](#envio) · [Atualizações](#atualizações) · [Idiomas](#idiomas) · [Compilar a partir do código-fonte](#compilar-a-partir-do-código-fonte)

## Instalação

1. Instale o driver [Npcap](https://npcap.com) (o medidor precisa dele para ver o tráfego do jogo; ele
   não faz parte do instalador).
2. Baixe `AionDpsMeter-win-Setup.exe` da [versão mais recente](../../releases/latest) e execute-o.
   Ele é instalado no seu perfil de usuário e inicia o medidor — sem direitos de administrador, sem precisar do .NET.
3. Inicie o medidor e depois entre com o seu personagem. O medidor lê seu personagem, equipamento, habilidades e
   quadros de Daevanion diretamente do jogo; o servidor em que você joga é detectado automaticamente.

## O que ele faz

### A interface do 2.0: painel, widgets e designer de overlays

O programa abre como uma única janela com as abas **Painel**, **Combate e análise** e **Personagem**, e as ferramentas agrupadas em **Ferramentas** (Mundo, Combate e streaming e **Cliente**, para as configurações do próprio programa). Planejamento (Lista de verificação, Pontos da semana, Atributos Principais, Calculadora de stats) fica na aba Personagem. Cada página de ferramenta tem uma aba **Exibição** e uma aba **Configuração**. O **painel** é um quadro que você organiza sozinho: mova um widget pelo título, redimensione-o pelo canto, retire-o com a cruz e coloque-o de volta com o sinal de mais; a lista de tarefas, os chefes mundiais, os números-chave, a última luta de chefe, a atualização, os anúncios e os Twitch Drops são widgets, e cada página do aplicativo pode virar um. Você pode ter vários painéis. Cada widget também pode ficar sobre o jogo como um overlay.

Pressione **Ctrl+Alt+D** para abrir o **designer de overlays**: ele escurece a tela e permite arrastar, redimensionar e encaixar cada overlay e widget (as opções de grade e encaixe ficam na barra dele), e uma engrenagem em cada overlay abre a cor de fundo, a opacidade do fundo e a opacidade do texto. **Esc** o fecha. Com **Alt** pressionada, cada overlay aceita cliques e mostra um cadeado, um olho e uma engrenagem; a engrenagem abre uma pequena janela de configurações no jogo só com as configurações desse overlay. Um botão redondo no jogo (no canto superior esquerdo por padrão, só aceita cliques enquanto Alt está pressionada) também abre o designer.

### Dano e cura ao vivo para todos

Cada jogador do seu grupo ou raide com nome, dano total, DPS e uma barra de participação; facção e classe são
exibidas como ícones. Filtre por classe, grupo ou alvo. O filtro **Mob/Boss** alterna entre o DPS geral e o
verdadeiro **iDPS** por alvo; os chefes são reconhecidos a partir dos dados do próprio jogo e exibidos pelo nome. Um
seletor **PvE/PvP** separa os dois, e um wipe em um chefe recebe uma entrada própria (uma caveira marca uma tentativa
após a qual o chefe voltou à vida cheia).

### Cinco visualizações e três aparências

**Dano**, **Cura**, **Dano recebido** e duas visualizações **Tudo em Um**. Alterne com as fichas
de modo na página do medidor ao vivo (e no widget do medidor enquanto o designer de overlays está aberto). *Tudo em Um* mostra dano recebido,
cura e total lado a lado, *Tudo em Um Compacto* mantém as conhecidas colunas de DPS e total e coloca
cura e dano recebido em uma pequena segunda linha abaixo do nome.

O medidor ao vivo tem três **aparências**, escolhidas por overlay no designer de overlays: **Fichas** (uma ficha por jogador, o padrão), **Compacta** (um painel com cabeçalho, o chefe enfrentado e uma linha densa por jogador) e **Própria**, em que você monta as linhas a partir de um modelo (posição, nome, classe, dano, DPS, parcela, recebido, cura, poder, mortes e mais) e mantém a sua própria lista de modos; as cinco visualizações padrão não se aplicam à Própria, e o atalho de modo percorre ali os seus próprios modos.

<p align="center">
  <img src="Web-Frontend/images/features/mode-all@2x.webp" width="460" alt="Visualização Tudo em Um: dano recebido, cura e dano total lado a lado">
  <img src="Web-Frontend/images/features/overlay-chips@2x.webp" width="380" alt="O overlay que não captura cliques, como pequenas fichas sobre o jogo">
</p>

### Um overlay que não captura cliques

O widget do medidor ao vivo fica sobre o Aion 2 como pequenas fichas (ou uma lista compacta) sem
capturar um único clique. Opacidade, barras de participação no dano, a vida do chefe e o dano recebido por jogador
são opções. O painel compacto pode, opcionalmente, deixar os cliques do mouse passarem para o jogo. O overlay só é desenhado enquanto o jogo está em primeiro plano. Mostre os overlays e oculte a janela de qualquer lugar com **Ctrl+Alt+F12**.

Opcional (**Ferramentas → Cliente → Geral**, ocultar durante os menus do jogo, desligado por padrão): o medidor e seus overlays saem do caminho enquanto um dos menus do jogo está aberto (mapa, inventário, legião, loja, Esc ...) e voltam quando você o fecha. Isso funciona pelo cursor do mouse: no modo de controle que esconde o cursor enquanto você joga, o jogo o mostra quando um menu abre; manter pressionada a tecla de mostrar o cursor (Alt por padrão) mantém o medidor visível para que você possa clicar nele, e o atalho dos overlays os mostra durante o menu aberto. No modo de controle clássico o cursor está sempre visível, então os menus não podem ser distinguidos; o medidor percebe isso durante a luta e simplesmente continua visível.

### Detalhamento de habilidades de cada jogador

**Clique duas vezes** em um jogador: cada habilidade com acertos, taxa de crítico, total, mín., máx. e média, dividida por alvo,
além de uma curva de DPS ao longo de toda a luta. As taxas de crítico são lidas diretamente dos dados de acerto do servidor, portanto são exatas. A tabela também mostra como os golpes de uma habilidade acertaram: **Costas**, **Frente**, **Perfeito**, **Duplo** e **Multi** (vários golpes em um único acerto) como a parcela de seus acertos diretos, lida dos dados de acerto. Duplo (cerca do dobro de dano), Perfeito (um pequeno bônus) e Defesa foram conferidos com o dano que causam; Costas e Frente vêm de um byte de direção que ainda não foi verificado no jogo, e a janela avisa isso.

<p align="center">
  <img src="Web-Frontend/images/features/details@2x.webp" width="640" alt="Detalhamento de habilidades de um jogador com uma curva de dano ao longo do tempo">
</p>

### Rotação, efeitos e stagger

A mesma janela tem mais duas abas. **Rotação** desenha numa linha do tempo cada habilidade que o jogador usou, no momento em que a usou: as habilidades de apoio na faixa de cima, as de dano abaixo, e uma habilidade intercalada logo após outra, uma linha mais abaixo, de modo que uma sequência de intercalações parece uma escada. Por trás corre o DPS do jogador (a média dos últimos cinco segundos) e os momentos em que um monstro ficou em stagger. Arraste para se mover pelo combate, **Ctrl + roda** aplica zoom e, ao passar o cursor sobre um ícone, vê-se o uso (quando, qual uso de quantos, o tempo desde o anterior, o DPS naquele momento). Abaixo ficam a **Abertura** (as primeiras habilidades, por ordem) e a *rotação em resumo*: Usos, Por min, Intervalo entre dois usos, Primeiro e a parte do dano. **Efeitos** lista cada efeito que esteve no jogador com o seu tempo ativo, a parte que veio do próprio jogador, quantas vezes foi aplicado e quem o deu; um efeito que dois jogadores mantiveram ao mesmo tempo conta uma só vez.

O **analisador de combate** (veja abaixo) mostra a rotação de cada luta gravada: uma faixa por habilidade ao longo de toda a luta, uma lupa com as imagens das habilidades por ordem, a abertura, a maior pausa e as cadeias usadas e perdidas. Só contam os usos reais, não as passivas nem os efeitos que disparam sozinhos. Partidas salvas em um arquivo com os dados de rotação mostram a rotação de novo ao serem carregadas.

<p align="center">
  <img src="Web-Frontend/images/features/rotation@2x.webp" width="640" alt="A rotação de um jogador no analisador de combate: a abertura, a maior pausa, as cadeias usadas, as habilidades por ordem e uma faixa por habilidade">
</p>

### Replay de uma luta contra um chefe (teste inicial)

No analisador de combate, **Replay** mostra de novo uma luta contra um chefe. Um único eixo de tempo mostra a vida do chefe, os seus ataques e stagger, e uma faixa por jogador com o seu dano, as habilidades mais fortes e as mortes; clique ou arraste para ir a esse momento, ou salte para uma morte, um stagger ou o golpe mais forte. Abaixo, o mapa do jogo mostra quem estava onde: o seu grupo como emblemas de classe, o chefe com a direção para onde olha e as áreas das habilidades que ele está preparando (tracejadas enquanto o tamanho ainda é um palpite). Ao lado do mapa, uma lista conta o que aconteceu. Reproduzir e pausar (Espaço), velocidades de metade a quatro vezes, ← e → avançam ou recuam cinco segundos. O mapa também abre em uma janela própria.

As posições são as leituras do próprio jogo: ele envia-as com os movimentos e as habilidades, não a intervalos regulares, por isso um percurso é desenhado em linha reta entre duas delas. O jogo nunca diz qual é o tamanho da área de um ataque: o medidor aprende o tamanho de cada habilidade a partir de quem ela atingiu e guarda-o entre lutas. Só são mostrados o seu grupo e os chefes, nunca outros jogadores. Uma luta mantém o seu replay no histórico local; as lutas gravadas por uma versão mais antiga não têm nenhum.

<p align="center">
  <img src="Web-Frontend/images/features/replay@2x.webp" width="640" alt="O replay de uma luta contra um chefe: a vida do chefe e uma faixa por jogador em um eixo de tempo, o mapa de quem estava onde e a lista do que aconteceu">
</p>

### Todo o seu personagem num relance

A página **Perfil** da aba Personagem mostra o que o jogo envia sobre você: equipamento com nível de item e
encantamento (incluindo o estágio de Amplificação acima de +15), arcana, conhecimento de espécies, todas as habilidades com seus níveis
e os quadros completos de Daevanion. Ela guarda o seu último login, portanto nunca fica vazia. Passe o mouse sobre uma peça para ver seus
detalhes (pedras, atributos sorteados, pedra divina).

O medidor também percebe qual dos seus **presets de habilidades** está ativo e guarda todos os que já viu: níveis de habilidades, stigmas e pedras. A aba de habilidades mostra cada preset com as pedras das suas habilidades, e a dica de uma habilidade lista as pedras e os efeitos que um stigma desbloqueia, com as palavras do próprio jogo.

<p align="center">
  <img src="Web-Frontend/images/features/character-gear@2x.webp" width="640" alt="A janela Personagem com equipamento, níveis de item e encantamento">
</p>

### Mapa interativo com mascotes e coleta

Um overlay de mapa mostra a sua posição, os pontos de surgimento das mascotes que você procura e os pontos de coleta que você
ativou — ervas, minérios, madeira, gemas e mais — sem precisar alternar para um site com Alt+Tab. Só é listado o que a sua
própria facção pode usar, e a última posição conhecida permanece no mapa enquanto o jogo está fechado. As configurações de
mascotes listam todas as regiões de Verteron, Altgard e do Abismo com suas mascotes e o seu próprio nível de mascote, além de uma
aba **Raros** para mascotes com poucos pontos de surgimento. Setas na borda apontam para a mascote ou o item coletável mais próximo. Dentro de uma masmorra ou instância de grupo, o mapa muda para essa instância (26 mapas feitos com as imagens do próprio jogo, para as instâncias que têm monstros de mascote) e mostra os monstros de mascote dela.

<p align="center">
  <img src="Web-Frontend/images/features/map@2x.webp" width="520" alt="O mapa interativo com pontos de surgimento de mascotes e a lista de mascotes">
  <img src="Web-Frontend/images/features/gathering@2x.webp" width="230" alt="Configurações de coleta: ative o que aparece no mapa">
</p>

### Quadro de horários de eventos com lembretes

Um overlay lista os próximos eventos — Campo de Batalha (Battlefield), os cercos do Abismo (Artifact Siege), o Festival Shugo,
o Ataque Aéreo de Beritra, a Fenda do Espaço-Tempo e mais. Escolha um som e o volume por evento e seja lembrado
alguns minutos antes de ele começar. Um único botão liga ou desliga todos os lembretes. Os horários seguem o relógio UTC do servidor do jogo, então são os mesmos em todas as regiões e no horário de verão e de inverno, e são mostrados no horário do seu PC. Os chefes executores do Abismo (seg, qui, sáb) e a Senhora Guardiã Nahma (sex, dom) também são listados, e há onze sons de notificação para escolher.

<p align="center">
  <img src="Web-Frontend/images/features/timetable@2x.webp" width="380" alt="Configurações de horários com um som e volume por evento">
</p>

### Chefes mundiais no seu overlay

Ative um chefe de campo para ver o seu cronômetro no overlay e ouvir o seu som assim que ele aparecer. Os horários
vêm diretamente do jogo; o servidor os envia para o mapa em que você está, e os outros mapas mostram os deles
depois que você passar por lá. Som e volume são definidos por chefe, agrupados por região.

<p align="center">
  <img src="Web-Frontend/images/features/worldboss@2x.webp" width="380" alt="Configurações dos chefes mundiais: cada chefe de campo por mapa com o tempo de reaparecimento, um interruptor, som e volume">
</p>

### Overlay de rede

Se você o ligar, a ferramenta também envia um pequeno ping por segundo ao seu roteador, a 1.1.1.1 e ao servidor do jogo (um pedido de eco sem nenhum conteúdo) para descobrir de onde vem um travamento; com o overlay e a página de rede desligados, nada é enviado.


Ping, jitter, tráfego, perda de pacotes e há quanto tempo você está online, medidos a partir do tráfego que o seu PC
já recebe. Os valores passam de verde para vermelho conforme a conexão piora. Escolha as linhas que deseja,
fixe-o no lugar e ative ou desative com o seu interruptor.

<p align="center">
  <img src="Web-Frontend/images/features/network-overlay@2x.webp" width="340" alt="O overlay de rede: ping, jitter, tráfego e perda de pacotes">
</p>

### Calculadora de stats (beta)

Veja o que uma mudança de stats faz com o seu dano antes de trocar uma peça. Ela parte dos seus próprios stats como o jogo os envia; você indica de que lado ataca mais (frente, costas, não sei) e sua taxa de crítico, ou toma os dois do seu último combate. Digite uma mudança em qualquer stat e leia o dano com ela contra o dano atual, além de quanto de cada stat dá um por cento a mais. O modo especialista acrescenta buffs e a resistência do chefe e ainda está em beta. O resultado é uma estimativa, porque a fórmula de dano do jogo não é publicada: diz «3,8 % a mais», nunca «tanto dano». **Iniciar gravação** anota seus stats e os golpes de um combate por até 10 minutos; **Enviar** os envia depois de mostrar exatamente o que sai - sem nome, sem legião, sem endereço IP, só um identificador aleatório da sua instalação - para melhorar a calculadora. A ideia vem do Stat Efficiency Calculator do [RATmeter](https://github.com/Kuroukihime/AIon2-Dps-Meter); o layout, o código e a fórmula são nossos.

### Relatório de rede

Em **Ferramentas → Combate e streaming → Análise de rede**: **Salvar relatório** grava os últimos 15 minutos da sua conexão (ping, jitter, perda de pacotes, tempos de resposta do roteador, da internet e do servidor do jogo, pausas e sua causa, tipo de adaptador) em um arquivo JSON formatado chamado `aiondps_VERSAO_DATA_HORA.json`, onde você escolher; **Enviar relatório** envia o mesmo relatório ao desenvolvedor. Ele não contém nenhum endereço IP seu nem nomes (nem do PC, da conta do Windows, de um adaptador, de um personagem ou de uma legião); antes de enviar, uma janela lista o que ele contém e o que não contém. A ideia de um relatório de diagnóstico salvo vem do diagnóstico de ambiente do medidor Aletheia.

### Overlay de combate

Uma moldura transparente com até três elementos, cada um dos quais você posiciona e dimensiona separadamente:

- **Barra de conjuração do chefe:** no momento em que um chefe começa uma habilidade, você vê o nome dela, uma barra que diminui com o tempo restante e em quem ela está mirada (você em vermelho). Uma habilidade que atingiu vários jogadores é marcada como **ÁREA**; **LETAL** significa que o maior golpe que você recebeu dela até agora é pelo menos igual à sua vida atual. O medidor aprende cada habilidade (se é em área ou não, quando o dano dela chega) e a lembra entre as sessões.
- **Alvo do alvo:** um bloco que se move, redimensiona e escala de uma vez, com partes que você também pode posicionar separadamente dentro dele. Se o alvo que você selecionou com Tab estiver mirando em alguém, você vê em quem: um chefe com imagem e nome, um jogador com o emblema da classe e o nome. A **barra do curandeiro** (opcional) acrescenta ao bloco a barra de vida desse alvo e seus debuffs (ou buffs).

Organize-o no designer de overlays (**Ctrl+Alt+D**): arraste o corpo de um elemento para movê-lo, puxe as bordas para redimensioná-lo, puxe o canto para escalá-lo; a alça no canto inferior direito de toda a moldura escala todos os elementos juntos. Bloqueado, ele deixa os cliques passarem e só aparece enquanto o jogo está em primeiro plano. A voz do Windows escolhida também pode **anunciar as conjurações de chefes** por voz (com ou sem o nome da habilidade, em você, em todos, letal), mesmo com o overlay desligado enquanto o Aion está em primeiro plano; as configurações têm frases de exemplo para ouvir. O atalho *overlays mostrados / ocultos* (**Ctrl+Alt+F12**) o mostra e oculta junto com os outros.

<p align="center">
  <img src="Web-Frontend/images/features/combat-overlay@2x.webp" width="480" alt="O overlay de luta de chefe: duas conjurações de chefe com barra de tempo e o bloco «Alvo do alvo» com imagem, nome, barra de vida e debuffs">
</p>

### Mais na caixa de ferramentas

- **Skill Assist:** as suas próprias habilidades como círculos com anéis de recarga (os tempos são estimativas, marcadas com `~`), as habilidades seguintes que o jogo acabou de abrir e os efeitos sobre você, como janela, widget ou overlay.
- **Teste no boneco:** um teste de dano cronometrado num boneco de treino (padrão 2:00, o relógio começa no seu primeiro golpe). As execuções são guardadas, podem ser comparadas lado a lado, e a ferramenta estima se uma diferença é real ou ruído (intervalo de 95 %) e quanto vale um nível de habilidade.
- **Calculadora de equipamento (Best in Slot):** avalia cada peça que você veste de S+ a F, mostra o melhor item para a sua raça, classe e espaço, as linhas de vinculação da alma com a chance de cada linha nesse nível, a linha da Pedra Filosofal e a cadeia de crafting até o melhor item. *O que trocar primeiro?* lista as linhas de vinculação da alma que vale a pena trocar, começando pela que mais aproxima você do objetivo do guia. Ela só lê; as recomendações de pedras virão depois.
- **Kinah e Pontos do Abismo:** o que você tem, como mudou, o que rendeu e com o que foi gasto (masmorras, mercado, aprimoramento, tarefas e mais), até cada lançamento. Lido do jogo e guardado no seu PC.
- **Melhores lutas:** cada chefe com o seu melhor iDPS e o seu maior dano, a sua última luta ao lado, a etapa alcançada em cada chefe do Pesadelo e os novos recordes dos últimos 7 dias. Um clique em um chefe mostra as suas lutas contra ele.
- **Planejador de pontos da semana:** os pontos semanais das missões da temporada contra as etapas de recompensa e um plano para o tempo que você tem até o reset semanal, por pontos por minuto.
- **Guia da Ludra:** nomeia cada ataque da Ludra Eterna e o que fazer, com uma previsão dos próximos (a Ludra é até agora o único chefe com guia).
- **Alerta PvP (Abismo):** um som quando o primeiro inimigo aparece à vista e outro quando um inimigo mira em você. Somente áudio.
- **Comparar jogadores:** dois ou mais jogadores lado a lado a partir de sessões ao vivo, arquivos salvos ou uma luta pública, com as habilidades ordenadas pela diferença para o primeiro jogador.
- **Última instância, Morto por, debuffs:** as lutas contra chefes da sua última instância com links para copiar para o chat ou o Discord, uma visualização de quem matou você e com qual habilidade, e os debuffs no seu grupo e em você mesmo com contagens regressivas.
- **Rastreador de mascotes e rastreamento de cubos ocultos:** o mapa, as configurações de mascotes (cada região com o seu nível de mascote, mais uma aba **Raros**), o overlay do nível de mascote e o mapa de farm mostram quais mascotes ainda faltam e onde conseguir cada uma. Os cubos ocultos podem ser marcados no mapa; um som de proximidade apita mais rápido quanto mais você se aproxima, com um aviso de chegada e um tom de fora de alcance, e a lista de verificação conta as suas chaves do cubo oculto.
- **Nível de mascote e mapa de farm:** mire num monstro para ver a mascote dele e o seu nível; o mapa de farm calcula onde farmar a seguir as suas mascotes que faltam (Verteron, Altgard, Abismo Inferior e Exterior).
- **Editor de temas e 11 temas:** pré-visualização ao vivo, cores para cada parte, uma cor de barra ou uma por classe, exportação e importação.
- **Overlay de atalhos**, uma **janela de feedback** (gravação criptografada opcional que só o desenvolvedor pode ler) e um **assistente** na primeira inicialização. Se você recusar a política de privacidade, o programa roda em modo restrito: nada é enviado e só ficam a lista de dano e algumas ferramentas de planejamento.

A lista completa e verificada de todos os recursos está em [FEATURES.md](FEATURES.md).

### Saque, atributos e a lista de tarefas diárias

Estas são ferramentas em **Ferramentas**. A ferramenta **Saque** mostra o que você pega do chão, por sessão e mapa, como uma página e como um overlay. A ferramenta **Atributos Principais** mostra o anel de atributos com os seus pontos, o que cada atributo e valor de Lorde faz (0,1 % por ponto), todos os bônus somados e uma aba de estatísticas que explica cada estatística com a sua parte vinda do anel. A **lista de tarefas** mostra todos os seus personagens em uma tabela, lida do jogo no login: Energia de Od, Pesadelo, tarefas obrigatórias, Rito de Ascensão, corredores, missões de evento e o que eles possuem, com barras e em vermelho o que está prestes a se perder. Um clique em um personagem abre a página dele. Cada ferramenta lembra a sua própria largura e altura.

### Calculadora de crafting

Marque as receitas que você quer fabricar e quantas vezes (para a conta toda, assim seus personagens secundários também as veem, ou para um só personagem), e a **calculadora de crafting** lista, receita por receita, quais materiais ainda faltam. Os intermediários são decompostos no que você realmente precisa coletar: três martelos de ferreiro precisam de 18 barras, ou seja, 36 de minério, e as barras que você já tem contam primeiro. O estoque é lido do jogo, do inventário, do armazém do personagem e do armazém da conta, e um material que está em um armazém diz isso. Deixe a página aberta em um segundo monitor ou mostre a mesma lista como overlay no jogo. As receitas vêm das tabelas do próprio jogo; a ordem da sua lista decide qual receita recebe o estoque primeiro. Entre uma vez para o estoque ser lido; o que você move entre o inventário e um armazém aparece depois da próxima ordenação.

### Anúncios e Twitch Drops

Um botão de megafone abre os anúncios oficiais da NCSoft no aiondps.com — manutenção, quedas, novos
servidores, transferências de servidor, compensações — dos mais novos para os mais antigos, com uma etiqueta colorida por tipo e um filtro. Enquanto
uma campanha de Twitch Drops de AION 2 está em andamento, um botão Twitch abre uma página com as suas recompensas, as horas que você
precisa assistir, uma contagem regressiva e as transmissões que têm Drops ativados agora. Uma marca *Novo* aparece quando
algo é mais recente que a sua última visita.

<p align="center">
  <img src="Web-Frontend/images/features/announcements@2x.webp" width="430" alt="Anúncios oficiais de AION 2 com filtro por tipo">
  <img src="Web-Frontend/images/features/twitchdrops@2x.webp" width="430" alt="Campanhas de Twitch Drops com recompensas e transmissões ao vivo">
</p>

### O medidor na sua stream (OBS, Streamlabs)

Mostre o medidor ao vivo sobre o seu jogo sem filmar a janela dele: ative **Overlay de stream para OBS** na aba Configuração da ferramenta Streaming, depois use **Copiar link para o OBS** (ou, no ícone da bandeja, *Copiar link do overlay de stream (OBS)*), adicione uma fonte **Navegador** no OBS ou no Streamlabs, cole o link e defina o tamanho da fonte. A página acompanha o medidor ao vivo: a visualização atual (dano, cura, dano recebido, tudo em uma), os jogadores com ícone de classe e barras e a vida do chefe. Adicione `?scale=1.5` ou `?rows=5` ao link para ampliá-la ou mostrar menos linhas.

Também funciona com **dois PCs** (o jogo em um, o OBS no outro): copie o link para o PC de streaming, ele contém o endereço do PC do jogo na sua rede. Só a sua própria rede acessa, nunca a internet; o link tem uma chave aleatória (**Nova chave** invalida o link antigo), só `GET` é atendido, a página não carrega nada de outro lugar e nada é enviado a ninguém. O Windows pode perguntar uma vez se permite o medidor no firewall: permita para redes privadas. Os nomes dos jogadores ficam **desligados por padrão** - todos aparecem pela classe, como nos envios - e podem ser ligados no mesmo cartão de configurações.

### Histórico e estatísticas

Os seus combates, personagens e os contadores da lista de tarefas ficam guardados num banco de dados no seu PC (as entradas mais antigas são reduzidas após 90 dias); nada disso é enviado. A aba **Personagem** mostra as suas instâncias, as mortes de chefes com o melhor DPS, a evolução do nível de equipamento e do poder de combate ao longo do tempo com uma lista do que mudou em cada dia, o anel de atributos e um cartão de estatísticas montado como a janela de estatísticas do jogo e — se você permitir a consulta — o que o aiondps.com guarda sobre o seu personagem a partir dos envios de todos.

### Analisador de combate

Cada mapa e instância é gravado como uma partida própria e listado por dia, com a imagem, o tempo e o resultado de cada luta contra um chefe, o grupo e as mortes. A página mostra também quanto da vida perdida pelo chefe foi contado.

<p align="center">
  <img src="Web-Frontend/images/features/sessions@2x.webp" width="760" alt="A lista de lutas no analisador de combate: cada partida com as imagens, os tempos e os resultados dos seus chefes">
</p>

Um clique em um chefe abre essa luta, um clique na linha a partida inteira: cartões para cada jogador com aquilo em que foi melhor, e abas para **habilidades, rotação, buffs e debuffs** (quanto tempo, de quem, também no chefe) e o jogador com o seu equipamento. Você alterna entre **dano, cura e dano recebido**, e vê o recorde do grupo e quanta vida o chefe ainda tinha. O próprio medidor continua gravando em segundo plano. Guarde uma partida com um clique, pesquise em todos os dias, ou salve uma partida como arquivo e carregue-a de novo. Um arquivo pode levar a rotação, os efeitos e os dados de replay (uma opção que é lembrada; o arquivo fica bem maior, cerca de 0,5 a 5 MB em uma luta de chefe de cinco minutos).

## Como usar

A gravação começa assim que o medidor está em execução. **Pausar descarta** em vez de adiar: os eventos
durante uma pausa são ignorados de vez, então retomar nunca reproduz uma luta da qual você ficou de fora.

- **Copiar** coloca na área de transferência um ranking de uma linha, pronto para o chat (`Nome 1.234.567 (890), …`); **Copiar tudo**
  gera uma tabela em markdown do Discord.
- A aparência é definida em **Ferramentas → Cliente → Geral**: um de 11 temas (ou o seu próprio design no editor de temas), tamanho da fonte, idioma, iniciar com o Windows; a aparência e a opacidade de cada overlay são definidas no designer de overlays.
- A janela principal lembra o tamanho, a posição e o estado maximizado. Os chips do medidor mostram uma caveira com o número de mortes e uma barra com a parte da luta em que o jogador esteve ativo; a lista de verificação traz as dez missões de evento semanais; os eventos do cronograma podem ser lidos em voz alta. Se o som parar ou sair no dispositivo errado, **Ferramentas → Cliente → Geral → Restart audio** lê os dispositivos de saída de novo, sem reiniciar o programa.
- Suas configurações sobrevivem a uma falha: o arquivo de configurações é gravado de uma só vez, e uma cópia da última inicialização fica ao lado dele. Se o arquivo for danificado, essa cópia é restaurada (o arquivo danificado é mantido ao lado). **Ferramentas → Cliente → Sistema → Redefinir todas as configurações** pergunta duas vezes e pode ser desfeito por 30 segundos; suas escolhas de envio e privacidade, a verificação de atualizações e seu personagem permanecem como estão.

<p align="center">
  <img src="Web-Frontend/images/features/settings@2x.webp" width="340" alt="Configurações: interface, overlay e comportamento">
  <img src="Web-Frontend/images/features/hotkeys@2x.webp" width="340" alt="Configurações: atalhos de teclado">
</p>

## Atalhos de teclado

Em todo o sistema, também enquanto o jogo está em foco. Clique em um campo em **Ferramentas → Cliente → Atalhos de teclado**, pressione a
combinação desejada (ela precisa de Ctrl, Alt, Shift ou Win); **×** a remove. Eles substituem os comandos de chat,
que não podem funcionar porque o chat do Aion 2 não é legível a partir do fluxo de rede.

| Padrão | Ação |
|---|---|
| **Ctrl+Alt+D** | Designer de overlays |
| **Ctrl+Alt+F12** | Overlays mostrados / ocultos (a janela some e os overlays ficam, ou a janela volta e eles somem) |
| **Ctrl+Alt+P** | Pausar / retomar |
| **Ctrl+Alt+X** | Limpar a sessão |
| **Ctrl+Alt+U** | Enviar dano do chefe |
| **Ctrl+Alt+C** | Copiar o ranking de dano (segue o modo escolhido) |

## Envio

- **Lutas contra chefes** são enviadas quando você clica em enviar (o botão de envio ou **Ctrl+Alt+U**): o
  chefe, os jogadores que participaram, dano, cura, dano recebido e habilidades. Só são aceitos os chefes que o jogo
  anunciou e que o catálogo conhece. O envio automático está disponível e **desativado por padrão**.
- **O perfil do seu próprio personagem** (nome, classe, nível, equipamento, habilidades, Daevanion, legião, servidor, classificações, Panteão, títulos, mascotes, asas, atributos, predefinições de habilidades com barras de ação e macros, energia de Odyle e um hash da chave da sua conta) pode
  ser enviado automaticamente alguns segundos após o login, para que você possa ser encontrado no site. Isso está
  **desativado por padrão**; ative em **Ferramentas → Cliente → Captura e envio**. Os perfis de outros jogadores só são enviados com um segundo interruptor, separado.
- Sem um envio, só a verificação de atualizações e os pedidos listados na [política de privacidade](https://aiondps.com/privacy) saem da sua máquina.

## Atualizações

O medidor se atualiza sozinho. Ele pergunta ao GitHub por uma versão mais nova na inicialização e a cada cinco minutos enquanto
está em execução, baixa-a em segundo plano e a ativa na próxima inicialização — sem instalador, sem aviso do
UAC. Quando uma atualização está pronta, uma linha verde aparece na linha de status (e um selo no
overlay transparente); clicar nela oferece reiniciar imediatamente. O botão de atualização no cabeçalho e a verificação no rodapé fazem o mesmo sob demanda.
Uma versão antiga continua enviando por 72 horas depois que a sucessora foi lançada, e depois precisa ser atualizada.

A verificação lê uma única URL e não envia nada além da própria requisição:

```
https://api.github.com/repos/SkeeveAN/Aion-DPS-Meter/releases
```

Desative em **Ferramentas → Cliente → Sistema**; a verificação manual continua funcionando quando está desativada.

## Idiomas

Inglês, alemão, francês, espanhol, russo, chinês (simplificado e tradicional), português (Brasil),
japonês e coreano — definido em **Ferramentas → Cliente → Geral**. Este README também está disponível em
[Deutsch](README.de.md), [Español](README.es.md), [Français](README.fr.md), [Русский](README.ru.md),
[中文](README.zh.md), [繁體中文](README.zh-TW.md), [Português (Brasil)](README.pt.md),
[日本語](README.ja.md) e [한국어](README.ko.md).

## Compilar a partir do código-fonte

```
cd Client
dotnet build
dotnet run -- selftest                              # self-checks (protocol, capture, decoding, ...)
dotnet run -- aion2-record <out.jsonl>              # record the game's traffic ("stop" ends it)
dotnet run -- aion2-replay <file.jsonl>             # replay a recording through the real decoder
dotnet run -- aion2-upload-dryrun <file.jsonl>      # build the uploads of a recording, send nothing
```

Somente Windows (WPF). `Tools/aion2-dat` lê as tabelas de texto do jogo (nomes em oito idiomas); veja o README dele.

## Uma observação sobre as regras dos servidores

A NCSOFT não aprovou esta ferramenta. A política de operação sanciona «programas não autorizados»: programas ou dispositivos que contornam proteções técnicas ou prejudicam o funcionamento normal, por exemplo programas que permitem ações que jogadores normais não conseguem realizar, bem como a criação ou distribuição desses programas e a modificação do software do cliente ou do servidor. Bots são citados à parte, e um aviso sobre o status de confiança da conta menciona «software suspeito» sem defini-lo. A NCSOFT cita comportamentos, não programas específicos; medidores de dano e a leitura passiva do tráfego de rede não constam nem são expressamente proibidos, mas a lista não é exaustiva. O medidor não joga por você, não automatiza nada, não aumenta dano nem velocidade, não lê a memória do jogo, não altera cliente nem servidor e não envia dados de jogo ao jogo (o ping da ferramenta de rede, que você mesmo liga, não leva nenhum conteúdo do jogo); que ele esteja fora da definição é a nossa leitura, não uma declaração da NCSOFT. Confira [as regras atuais](https://aion2.plaync.com/de-de/board/rules/list) e use por sua conta e risco.

## Aviso legal e licença

Aion 2 e todos os nomes, textos e arte relacionados são propriedade da NCSOFT. Este projeto não é afiliado, endossado nem conectado à NCSOFT; o conteúdo do jogo permanece com o seu proprietário. O código-fonte é publicado sob a [Licença MIT](LICENSE) — a licença cobre apenas o código, não qualquer conteúdo do jogo.

Os dados do jogo, ícones e mapas nas pastas `assets/` vêm do jogo para que a ferramenta os possa mostrar; pertencem à NCSOFT e não estão cobertos pela licença MIT. Os componentes de terceiros e as suas licenças estão listados em [THIRD_PARTY.md](THIRD_PARTY.md). Para comunicar um problema de segurança, consulte [SECURITY.md](SECURITY.md).
