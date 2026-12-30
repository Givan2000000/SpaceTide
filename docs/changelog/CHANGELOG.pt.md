# SpaceTide · Novidades

<p align="center">
  <a href="../../CHANGELOG.md">English</a> |
  <a href="CHANGELOG.de.md">Deutsch</a> |
  <a href="CHANGELOG.es.md">Español</a> |
  <a href="CHANGELOG.fr.md">Français</a> |
  <a href="CHANGELOG.it.md">Italiano</a> |
  <a href="CHANGELOG.nl.md">Nederlands</a> |
  <a href="CHANGELOG.pl.md">Polski</a> |
  <strong>Português (Brasil)</strong> |
  <a href="CHANGELOG.ro.md">Română</a> |
  <a href="CHANGELOG.sv.md">Svenska</a> |
  <a href="CHANGELOG.da.md">Dansk</a> |
  <a href="CHANGELOG.nb.md">Norsk bokmål</a> |
  <a href="CHANGELOG.fi.md">Suomi</a> |
  <a href="CHANGELOG.cs.md">Čeština</a> |
  <a href="CHANGELOG.sk.md">Slovenčina</a> |
  <a href="CHANGELOG.hu.md">Magyar</a> |
  <a href="CHANGELOG.hr.md">Hrvatski</a> |
  <a href="CHANGELOG.sr.md">Srpski</a> |
  <a href="CHANGELOG.bg.md">Български</a> |
  <a href="CHANGELOG.el.md">Ελληνικά</a> |
  <a href="CHANGELOG.tr.md">Türkçe</a> |
  <a href="CHANGELOG.ru.md">Русский</a> |
  <a href="CHANGELOG.uk.md">Українська</a> |
  <a href="CHANGELOG.zh.md">简体中文</a> |
  <a href="CHANGELOG.zh-Hant.md">繁體中文</a> |
  <a href="CHANGELOG.ja.md">日本語</a> |
  <a href="CHANGELOG.ko.md">한국어</a> |
  <a href="CHANGELOG.vi.md">Tiếng Việt</a> |
  <a href="CHANGELOG.id.md">Bahasa Indonesia</a> |
  <a href="CHANGELOG.ms.md">Bahasa Melayu</a> |
  <a href="CHANGELOG.th.md">ไทย</a> |
  <a href="CHANGELOG.hi.md">हिन्दी</a> |
  <a href="CHANGELOG.bn.md">বাংলা</a> |
  <a href="CHANGELOG.ar.md">العربية</a> |
  <a href="CHANGELOG.he.md">עברית</a> |
  <a href="CHANGELOG.fa.md">فارسی</a> |
  <a href="CHANGELOG.ur.md">اردو</a>
</p>

## 1.6.0

### Novidades

- **Registros → Notificações**. As últimas 200 mensagens são mantidas até você fechar o SpaceTide.
- **O histórico do seu armazenamento.** O gráfico de **Alterações no disco** mostra o que foi adicionado e o que foi liberado em cada hora, dia, semana ou mês, usando as cores das pastas onde isso ocorreu. **Camadas** mostra como cada pasta cresceu ou diminuiu, e **Linha** mostra apenas o espaço utilizado. Ao lado do gráfico, as pastas que tiveram as maiores alterações são destacadas com uma pequena linha. Use a roda do mouse para ampliar, arraste os marcadores e a lista e o mapa mostrarão os arquivos correspondentes.
- **Análises horárias.** Em **Alterações no disco**, use a opção **Analisar automaticamente** para escolher um horário e verificar quando a próxima análise será realizada. Nos discos que oferecem suporte, o SpaceTide lê apenas o que foi alterado desde a última análise.
- **Escolha o que será verificado de acordo com a programação**, em **Configurações → Análises agendadas**: marque as unidades, adicione pastas e agrupe várias delas, dando-lhes um nome. Cada grupo indica quando a próxima verificação será realizada. As verificações de diferentes unidades são executadas simultaneamente, e apenas as unidades do mesmo grupo aguardam umas pelas outras.
- **O ícone indica que uma verificação está em andamento.** Ao lado do relógio, um círculo verde gira, e o botão na barra de tarefas exibe um ponto verde. **Configurações → Geral** desativa a função.
- Os **alertas de espaço em disco** agora são exibidos como um cartão próximo ao relógio. Eles aparecem quando um disco está quase cheio, desde que o SpaceTide esteja em execução, e não apenas após uma verificação agendada. Um único clique mostra o que está ocupando o espaço no disco, e a opção "**Não exibir novamente para D:**" encerra os alertas para essa unidade. Escolha o limite, seja em termos de porcentagem ou em GB, e as unidades a serem monitoradas em **Configurações → Geral**, ou desative os alertas.
- **Uma janela pequena para a Lixeira.** No menu da Lixeira, **Esvaziar a Lixeira com o SpaceTide…** pede confirmação e mostra o progresso em uma janela própria, com os botões **Pausar** e **Parar**. A janela principal do SpaceTide não abre mais para essa tarefa.
- **O ícone ao lado do relógio permanece visível** enquanto o SpaceTide estiver em execução, inclusive quando sua janela estiver aberta. Clique nele para retornar à janela. Em **Configurações → Geral → Mostrar ícone na bandeja**, você pode ocultá-lo.
- **Cores para cada tipo de gráfico.** Em **Configurações → Gráficos**, você encontrará os gráficos de todas as páginas em um só lugar, incluindo os gráficos de alterações de disco, cópia/movimentação, renomeação, recuperação, limpeza e status do disco. Eles seguem o tema escolhido, e cada um pode ter suas próprias cores. Uma imagem mostra exatamente o que você está alterando, e suas configurações predefinidas funcionam para todos eles.
- **Gerenciador de arquivos**, uma nova página para trabalhar com suas pastas: abra quantas quiser lado a lado, cada uma com suas próprias guias, e copie ou mova arquivos entre elas com um botão, uma tecla, o mouse ou o menu de clique com o botão direito.
- **Novas configurações padrão do painel.** Em **Configurações → Gerenciador de arquivos**, escolha visualizações e opções de ordenação separadas para pastas e **Este Computador**. Defina a ordem e a largura das colunas, a navegação pelas pastas, os itens ocultos, as barras de tamanho e muito mais. A pré-visualização seguirá suas escolhas. Os painéis abertos manterão suas configurações.
- **Pesquise no gerenciador de arquivos.** A lupa em um painel ou o atalho **Ctrl+F** encontra um nome na pasta, incluindo tudo o que está dentro dela, em toda a unidade ou em todo o computador, enquanto você digita. Ele tem todos os recursos da pesquisa em **Uso do disco**: o guia, suas pesquisas recentes e filtros por tipo, tamanho e última modificação. Copie, renomeie ou exclua diretamente nos resultados. Enquanto isso, uma unidade que nunca foi verificada é verificada, para que a próxima pesquisa seja instantânea.
- **Sugestões de digitalização.** Um cartão no canto oferece a opção de realizar uma digitalização quando um disco ainda não foi digitalizado, para que suas buscas sejam rápidas desde o início. Digitalize todo o PC com um único clique, escolha os discos ou continue trabalhando. Ao fechá-lo, ele pergunta se você deseja exibi-lo novamente.
- **Digitalizações interrompidas são detectadas.** Se o SpaceTide foi fechado durante uma digitalização, ele informa isso na próxima vez que for iniciado, lista as unidades que ainda não foram encontradas e oferece a opção de concluir a digitalização.
- Organize os painéis da maneira que desejar. Arraste um painel para o lado, acima ou abaixo de outro e veja imediatamente como todos eles ficarão dispostos. Extraia uma aba para criar um painel independente ou escolha um layout pré-definido. O SpaceTide memoriza os painéis, suas abas e seus tamanhos.
- Arraste os arquivos de um painel para outro e o SpaceTide perguntará se você deseja copiá-los ou movê-los. A opção "**Lembrar minha escolha**" define a ação permanentemente, e você pode encontrá-la novamente em **Configurações → Gerenciador de arquivos**.
- **Clique duas vezes ou uma vez.** Em **Configurações → Gerenciador de arquivos**, escolha como as pastas serão abertas no Gerenciador de arquivos.
- Na **Exibição**, uma pasta é mostrada com detalhes, como uma lista simples, em formato de blocos, com miniaturas em dois tamanhos ou como uma galeria de fotos, e a **Árvore de pastas** é exibida ao lado. Pressione a tecla **Espaço** para ver uma prévia maior e navegue pela pasta usando as teclas de seta.
- No gerenciador de arquivos, escolha **Opções** → **Ordenar por** ou clique com o botão direito para ordenar por nome, tamanho, última modificação ou tipo em qualquer visualização. Apenas a visualização **Detalhes** exibe os cabeçalhos das colunas.
- **Marque** arquivos e pastas com cores, adicione uma nota e escolha um ícone para uma pasta. As marcações permanecem associadas ao item quando você o renomeia ou move.
- Arquivos **ZIP, 7z, RAR e TAR** são abertos como pastas. Explore o conteúdo, copie apenas o que você precisa, extraia tudo para uma nova pasta ou crie um arquivo ZIP com os itens selecionados. A extração utiliza todos os núcleos do seu computador. Um arquivo **ISO** é aberto como uma unidade de disco. Para formatos diferentes de ZIP, é necessário o Windows 11 ou uma versão atualizada do Windows 10.
- **Fixe** a pasta de um painel usando o botão no final do caminho. Suas pastas e unidades fixadas ficam em uma única linha acima dos painéis, e você pode acessá-las com apenas um clique. Arraste os itens fixados para mudar a ordem. Os atalhos de teclado seguem a nova ordem.
- Clique em um **ícone** de unidade que foi desconectada ou cuja pasta não existe mais, e o SpaceTide informará o que aconteceu. No gerenciador de arquivos, a pasta é aberta automaticamente quando você reconecta a unidade.
- **Arraste ou cole arquivos, pastas e unidades em qualquer página**, e o programa fará o que for necessário: renomear, copiar/mover e excluir, adicionando-os à lista; duplicatas e recuperação serão pesquisadas ali; os arquivos maiores, os tipos de arquivo e as alterações no disco mostrarão a pasta; aplicativos e jogos encontrarão o aplicativo ao qual um arquivo pertence. Uma pasta que for arrastada para o campo **Destino** na opção Copiar/Mover se tornará o destino.
- **Os caminhos copiados funcionam da mesma forma que os arquivos.** Copie um caminho no Explorador de Arquivos, em uma mensagem ou em um texto e pressione **Ctrl+V**: o uso do disco e o gerenciador de arquivos serão direcionados para lá, e as outras páginas usarão esse caminho. **Ctrl+Shift+C** copia o caminho da pasta aberta quando nada está selecionado.
- Digite um comando como `cmd` ou `code .` no local onde o caminho está indicado, e ele será executado na pasta aberta.
- As conexões **SFTP e FTP** são abertas no gerenciador de arquivos. Navegue pelos arquivos e copie-os em qualquer direção. O SFTP aceita uma senha ou um arquivo de chave. Se a conexão for interrompida, o SpaceTide reconecta e continua a cópia. Para usar outras ferramentas nos arquivos do servidor, copie-os primeiro para uma pasta local.
- **Desfazer retrocede pelas alterações mais recentes.** Se você renomeou ou moveu os mesmos arquivos novamente desde então, **Desfazer…** mostra quais execuções posteriores precisam ser revertidas primeiro e as desfaz na ordem correta. Ele verifica tudo com antecedência e informa o que não pode ser revertido e por quê, como um arquivo que foi alterado ou uma unidade que não está conectada. Nada é sobrescrito.
- O **Histórico** em **Copiar / Mover** e **Excluir** permite que você retorne a um trabalho na mesma janela. Minimize um trabalho em execução para iniciar outra lista e, em seguida, abra-o novamente a partir do Histórico. O **Registro de ações** também registra os trabalhos iniciados em outros locais.
- O **histórico de desfazer**, em **Configurações → Histórico e dados**, armazena a quantidade de dados que você desejar: cada execução, quantas execuções você escolher ou o máximo que couber no espaço que você definir.
- **Comparar** indica as diferenças entre duas pastas. **Comparar as duas pastas…** lista todos os arquivos de ambas as pastas lado a lado, incluindo todas as subpastas, em uma janela separada.
- **Registro de erros**, ao lado do **Registro de ações** e do **Histórico de análises**: o que não funcionou, com os arquivos e os motivos. Você pode pesquisar e salvar como um arquivo CSV.
- **Caminhos ao passar o mouse:** arquivos e pastas exibem seu caminho completo quando você os seleciona. Em **Configurações → Tamanhos e datas**, é possível exibir o caminho a partir da pasta aberta.
- Arraste imagens de um navegador e anexos de um e-mail diretamente para uma pasta.
- Na janela de **Pré-visualização** do gerenciador de arquivos, você pode ver o arquivo selecionado, seu tamanho, datas e atributos. Você pode reproduzir músicas e vídeos ou selecionar uma pasta para visualizar um mapa do seu conteúdo. As **Colunas de pastas** mostram o caminho acima da lista de arquivos. Selecione uma pasta para abrir a próxima coluna ou um arquivo para selecioná-lo abaixo.
- **Layout → Salvar predefinição…** no gerenciador de arquivos mantém os painéis com suas pastas e guias sob um nome, e um único clique os abre novamente. **Ctrl+Shift+T** restaura as guias e os painéis que você fechou.
- As **Opções** em cada painel permitem que você personalize as cores dos nomes dos arquivos por tipo, conte o tamanho das pastas, abra uma nova janela, imprima a lista ou exporte-a para CSV. **Exportar tudo…** exporta todos os painéis juntos. Cada lista segue a pesquisa, a ordem de classificação e as colunas visíveis do painel correspondente.
- **Níveis de pastas** no uso do disco e em cada árvore de pastas: linhas finas mostram a qual pasta cada item pertence. Linhas coloridas, tons ou nomes coloridos fazem o mesmo; escolha a opção que você achar mais fácil de ler, em **Configurações → Uso do disco**.
- A barra abaixo de **Uso do disco** mostra quais tipos de arquivos estão ocupando a pasta selecionada, e as barras de tamanho começam no ponto em que o nome de cada pasta aparece.
- A página **Uso do disco** mostra os resultados da pesquisa por tipo de arquivo e a porcentagem de espaço que ocupam no local selecionado. A barra inferior mostra o resultado que ocupa mais espaço e, se todos os resultados forem arquivos, o tamanho médio deles.
- **Abrir no Gerenciador de arquivos** e **Mostrar em Uso do disco** estão nos menus de clique com o botão direito, para que você possa continuar trabalhando com um arquivo ou pasta na outra página. As opções em **Ferramentas**, no mesmo menu, permitem enviar um ou vários itens para as funções Renomear, Duplicar, Copiar/Mover, Excluir e Recuperar.
- As funções de **copiar, mover e colar no gerenciador de arquivos** são executadas no próprio mecanismo do SpaceTide, o mesmo utilizado em Copiar/Mover.
- No gerenciador de arquivos, a opção **Novo** permite criar uma pasta, um arquivo de texto ou qualquer outro tipo de arquivo que seus programas ofereçam no Windows, como um documento do Word.
- **Cole uma captura de tela** usando **Ctrl+V**, e o gerenciador de arquivos criará uma imagem dela. A opção **Colar** está nos menus de clique com o botão direito, e o que você colou estará selecionado.
- **Excluir** pergunta uma vez, exatamente onde você está: **Lixeira** ou **Excluir permanentemente**. Em **Método**, você pode optar por que os arquivos sejam sobrescritos primeiro.
- No gerenciador de arquivos, o contorno mostra o painel ativo. Com três ou mais painéis, marque as caixas ao lado de suas guias ou use **Ctrl+clique** em seus cabeçalhos para escolher os painéis para **Trocar lados**, **Mesma pasta** e **Comparar**.
- Cada guia lembra a visualização de **Este Computador** que estava ativa. Pesquise apenas na pasta atual, filtre por uma ou mais cores de etiquetas ou clique com o botão direito em um arquivo para criar um atalho do Windows.
- **Uma única cor.** Aponte para uma cor na legenda de um gráfico ou mapa, e apenas os arquivos dessa cor permanecerão destacados. Clique para manter essa configuração e clique novamente para visualizar tudo.
- Organize as páginas na ordem que preferir: arraste os nomes delas na parte superior ou clique com o botão direito em uma delas.
- **Exibir → Redefinir todos os layouts…** restaura a ordem, os tamanhos e a visibilidade das seções em todo o aplicativo. As guias abertas e suas pastas permanecem no mesmo lugar.
- **Configurações** agora possui quatro grupos, com duas páginas novas. **Teclado** mostra as teclas de uso diário em uma imagem de um teclado, e **Explorador de Arquivos** contém tudo o que o SpaceTide faz nesse aplicativo.
- Em **Sobre**, **Novidades** abre as notas da versão no idioma do seu aplicativo. **Compartilhar com um amigo** copia uma mensagem curta com um link para o SpaceTide. Você também pode deixar uma gorjeta.
- Durante a instalação, você pode adicionar **SpaceTide…** ao menu de contexto do Explorador de Arquivos. Essa opção vem desmarcada.
- **Mais 12 idiomas**, totalizando 37: búlgaro, chinês (tradicional), croata, dinamarquês, finlandês, grego, hebraico, húngaro, norueguês, romeno, sérvio e eslovaco. O inglês do Reino Unido e do Canadá, o francês do Canadá e o português de Portugal têm suas próprias expressões, nas quais as pessoas nesses lugares usam palavras diferentes. O SpaceTide começa no idioma do seu Windows, e em **Configurações → Geral** você encontrará todos eles.
- O **Linux (WSL)** tem um grupo próprio no seletor de locais. Você pode analisar distribuições em execução e partições montadas, encontrar duplicados e copiar arquivos do WSL para outros locais. O Gerenciador de arquivos lista separadamente os locais das distribuições Linux em execução. A análise de **Este Computador** abrange apenas as unidades do Windows.
- Em **Visão geral**, inicie uma distribuição Linux quando precisar. O SpaceTide mantém a distribuição disponível após a verificação. Ao sair, o aplicativo pede confirmação antes de parar uma distribuição que ele mesmo iniciou. Você também pode desmontar uma partição verificada em /mnt/wsl/ sem desconectar o disco.
- **Arquivos duplicados no Google Drive** são identificados sem que você precise baixar seus arquivos. O SpaceTide compara os valores de verificação (checksums) que o Google Drive para desktop já possui em seu computador e não solicita nenhuma senha. Você pode pesquisar juntamente com seus outros dispositivos de armazenamento.
- **Arquivos duplicados no OneDrive, Dropbox e Box:** os arquivos no seu computador são comparados como qualquer outro. Os arquivos que estão apenas na nuvem nunca são baixados, e o SpaceTide informa quantos arquivos não foram incluídos. Ele também informa quando as cópias que você remove também são excluídas da nuvem.
- **Listas de limpeza** no Limpeza: ative o arquivo winapp2.ini, uma lista do que mais de 2.000 programas deixam para trás, e o SpaceTide mostrará o que ele encontra em seu PC. O arquivo winapp3.ini está disponível para usuários avançados, com um aviso. Nenhum item é marcado para você; **Mostrar a regra** indica a origem de cada item, e as listas são atualizadas sem a necessidade de uma nova versão do SpaceTide. Muito obrigado ao [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- As mesmas listas podem limpar as **entradas do registro**, como os arquivos abertos recentemente. Essa é uma opção independente. O SpaceTide primeiro salva um backup e, ao abrir o arquivo, restaura tudo.
- **Um teste de velocidade completo** em **Saúde do disco**. Escolha o que testar, o tamanho do arquivo e a frequência com que cada teste será executado. Ele possui blocos grandes e pequenos, um de cada vez ou vários simultaneamente, leitura e gravação combinadas, e 16 threads para SSDs NVMe. Veja os resultados em MB/s, GB/s, blocos por segundo ou tempo de resposta. O SpaceTide indica se os resultados são típicos para esse tipo de disco e marca aqueles que estão abaixo do esperado.
- **Todos os testes de velocidade são armazenados.** Um gráfico exibe todos os testes de um disco, permitindo que você veja imediatamente se ele ficou mais lento. Clique em um deles para ver todos os detalhes, e a opção **Copiar resultados** insere os dados em uma mensagem.
- **Ao longo do disco inteiro**, um disco rígido é lido desde o início até o fim, e é possível visualizar sua velocidade em cada ponto. Um local onde a leitura apresenta dificuldades se destaca.
- **O que o Windows encontrou em um disco.** A seção **Saúde do disco** indica quando o Windows realizou a última verificação de erros em um disco (chkdsk), como essa verificação terminou e quando foi a última vez que algo foi reparado, além de exibir o relatório completo. O SpaceTide precisa ser executado com privilégios de administrador para isso.
- **Quando o disco estará cheio?** O recurso **Alterações no disco** mostra a tendência do espaço utilizado e indica aproximadamente quando o disco estará cheio, caso a taxa de uso se mantenha a mesma das últimas semanas.
- **Selecione uma seção inteira** na ferramenta de limpeza usando a caixa ao lado do nome dela ou clicando com o botão direito, e digite o nome dela em **Filtrar por nome** para visualizar apenas essa seção.

### Alterações

- **Explore agora se chama Uso do disco**, pois é exatamente para isso que serve: ele mostra o que está ocupando espaço em seus discos. Seus gráficos, lista, pesquisa, filtros e marcadores permanecem os mesmos. Na parte superior, aparecem primeiro a **Visão geral**, o **Uso do disco** e o **Gerenciador de arquivos**, seguidos pelas outras visualizações de suas análises e, por fim, as ferramentas.
- Uso do disco começa com cinco colunas. Aumentar a largura da lista não revela mais colunas extras.
- Defina as cores das pastas de acordo com o espaço usado ou o número de arquivos. Você também pode escolher uma cor para cada tipo de arquivo ou usar a mesma cor para todas as pastas.
- O menu que aparece ao clicar com o botão direito em **Uso do disco** está mais curto agora. A opção **Abrir no Gerenciador de arquivos** está no topo, e o que não está mais presente é o que foi removido do menu.
- **O SpaceTide agora é um software de código aberto**, sob a Licença Pública Geral GNU (GPL-3.0). Você pode usá-lo, lê-lo, compilá-lo, modificá-lo e compartilhá-lo. Qualquer pessoa que o distribua deverá oferecer seu código-fonte sob a mesma licença. As versões anteriores mantêm a licença original.
- Os arquivos que você colar ou arrastar para **Uso do disco** e **Gerenciador de arquivos** agora serão copiados pelo próprio SpaceTide e exibidos em **Tarefas**, onde você poderá pausá-los, interrompê-los e verificar o status. Para a janela de cópia do Explorador de Arquivos, como antes, ative a opção **Usar esta janela também no SpaceTide** em **Configurações → Explorador de Arquivos**.
- Os arquivos que você arrastar e soltar com o botão direito do mouse em **Uso do disco** e no **Gerenciador de arquivos** exibirão uma mensagem perguntando se você deseja copiá-los ou movê-los.
- **Exibição → Organizar layout** funciona de acordo com o movimento do mouse: movê-lo para baixo coloca uma parte na parte inferior, movê-lo para cima a coloca na parte superior e, ao passar o mouse sobre outra parte, as duas partes trocam de lugar. Também funciona ao passar do limite da página.
- **Adicionar arquivos ou pastas…** abre diretamente o seletor de arquivos para as funções Renomear, Copiar/Mover e Excluir. Navegue usando o caminho acima da lista e mantenha suas seleções enquanto avança.
- **Alterações no disco**, que antes eram chamadas de “Changes”, agora identifica os arquivos. Ele lista tudo o que é novo, aumentou, diminuiu ou foi excluído entre duas análises, até o menor dos arquivos, e quando foi encontrado. A primeira análise com esta versão inicia a lista de arquivos. Antes disso, apenas as pastas de 1 MB ou mais eram identificadas. Os **dados escritos recentemente** também identificam os arquivos.
- **As análises programadas mantêm um registro de todas as suas alterações ao longo do tempo**, e é com isso que a página em **Configurações** começa agora. Ela mostra como esse registro se parece, um botão abre **Alterações no disco** e o que as análises precisam para serem executadas sozinhas está ali: a bandeja do sistema e a inicialização com o Windows. Após a primeira análise de uma unidade, **Alterações no disco** oferece a opção de configurá-las.
- **Faz uma varredura completa de apenas uma pasta.** A seta ao lado de **Atualizar** lê novamente todo o conteúdo da pasta aberta ou de toda a unidade, se for o caso. Demora mais do que a opção Atualizar, que lê apenas o que foi alterado, e o menu informa isso. **Ctrl+F5** executa a varredura na pasta aberta. No **Gerenciador de arquivos**, cada painel tem sua própria seta. O mesmo comando não está mais nos menus das páginas.
- **Esvaziar a Lixeira** é muito mais rápido em unidades NTFS e mostra o progresso, com as opções de **Pausar** e **Parar**. Depois de mover algo para a lixeira ao **Excluir**, a opção **Esvaziar Lixeira…** fica logo ao lado de **Desfazer**, permitindo que você libere espaço sem abrir a ferramenta de limpeza.
- O **registro de ações** contém todas as alterações que o SpaceTide faz em seus discos, incluindo novas pastas, arquivos compactados e aplicativos desinstalados. Esvaziar a Lixeira informa quantos itens foram removidos e quanto espaço eles ocupavam. Uma execução que você interrompeu ou que deixou algo pendente mostra o que foi feito e o que não foi.
- O **histórico de análises** e os tempos de análise indicam qual unidade foi lida com a opção **Análise rápida** e qual com a opção **Análise padrão**, e por quê.
- **A lista de pastas em “Uso do disco” tem as mesmas cores do gráfico ao lado**, para que você possa identificar rapidamente qual pasta corresponde a qual parte do gráfico.
- Um disco que está quase cheio agora exibe um alerta em todos os lugares: na **Visão geral**, em **Uso do disco** e nas listas, e não apenas em alguns locais.
- A seção **Saúde do disco** exibe a temperatura, o nível de desgaste e outras leituras em gráficos, para que você possa ver o que está dentro dos parâmetros normais e qual a distância até o limite. A lista SMART mostra o limite de cada valor e indica desde quando um determinado parâmetro começou a aumentar. A seção **O que ajudaria** informa quando um disco lento está quase cheio.
- O **gerenciador de arquivos** mostra o tamanho de cada arquivo e pasta por meio de uma barra atrás de cada linha. Em **Opções → Barras de tamanho**, você pode desativá-las.
- O painel ativo do **Gerenciador de arquivos** tem uma borda fina. Use o menu de **Opções** para alterar a visualização, as colunas e a navegação pelas pastas, sem afetar os outros painéis.
- **Copiar / Mover** mostra o quanto não cabe quando o destino é muito pequeno, e **Ver o que está ocupando espaço em C:** abre essa unidade no **Uso do disco**.
- Escolha um conjunto em **Duplicados** e o mapa mostrará, de uma vez, todos os seus arquivos duplicados. Se alguns deles estiverem em uma pasta que o mapa não exibe, ele indicará onde estão.
- O arquivo de paginação e o arquivo de hibernação não são mais exibidos no mapa em **Alterações no disco**. Uma única caixa de seleção os reativa, e a lista sempre os inclui.
- A opção **Limpeza** move os itens que não precisam ser limpos para a seção **Já está limpo** no final da lista e mostra quanto espaço está disponível no disco agora e depois da limpeza.
- A função **Renomear** mostra, na parte superior, o número de nomes que foram alterados, quantos permaneceram iguais e o motivo.
- Os pequenos gráficos ao lado das listas têm as cores correspondentes aos tipos de arquivo, o que facilita a leitura.
- Aponte para uma linha em **Excluir**, **Tipos de arquivo** ou **Limpeza** para ver a localização no mapa, como nas outras listas.
- Na seção **Visão geral**, agora há botões onde antes havia apenas um traço: **Medir agora** para verificar o espaço que o Limpeza pode liberar, **Pesquisar agora** para encontrar arquivos duplicados e **Análises agendadas…** para ver o que mudou nos últimos 30 dias.
- **Duplicados** mostra quantas cópias um conjunto possui e qual o tipo de arquivo, em vez de exibir apenas o nome de um deles. As cópias abaixo exibem seus caminhos completos, como antes.
- Os recursos **Duplicados** e **Recuperar** mantêm os resultados e as ações de arquivo juntos. Você pode escanear novamente os mesmos locais. Antes de alterar os locais, o SpaceTide pergunta se você deseja limpar os resultados e as marcações. Escolha **Cancelar** para mantê-los.
- Em **Recuperar**, use **Pausar** para retomar a mesma análise mais tarde. **Parar** encerra a análise e mantém os resultados encontrados até então. Você pode recolher a seção **Unidades pesquisadas** durante a análise.
- A barra abaixo de **Maiores arquivos** e **Tipos de arquivo** mostra o que está listado quando nada é selecionado.
- A linha na parte inferior da janela está mais curta. **Registros** abre o registro que você usou pela última vez e conta os novos erros, e um escudo representa os direitos de administrador.
- O mapa em **Alterações no disco** mostra apenas o que foi alterado. Quanto maior a caixa, maior a mudança. Clique em uma para encontrá-la na lista.
- Os **maiores arquivos** e os **tipos de arquivo** agora podem ser pesquisados por completo, da mesma forma que em **Uso do disco**: por nome, tamanho, tipo, última modificação e muito mais, com a ajuda do guia e das suas pesquisas recentes. Digite `size:>1gb` ou clique em **Mais de 1 GB** em **Filtros** para ver apenas os arquivos com tamanho superior a 1 GB.
- O **Guia** é aberto ao lado do campo de pesquisa. Clique novamente no campo para retornar às pesquisas e sugestões recentes, mesmo que já tenha inserido uma consulta. O **Guia de renomeação** é aberto ao lado das regras.
- **Encontrados** e uma lupa indicam os resultados da pesquisa. **Filtrado** e um funil mostram quando você refinou uma lista existente. As pesquisas exibem o tempo decorrido no canto inferior direito, com contagens e tamanhos no lado esquerdo.
- Limpe o campo de pesquisa para ver as pesquisas recentes e os atalhos para tipos, tamanhos e datas de arquivos. Para ocultar essas sugestões, feche-as e selecione **Não mostrar novamente** ou desative a opção **Sugestões de pesquisa** em **Configurações → Layout**.
- **Duplicados** mostra os resultados muito mais rapidamente. Em um disco rígido, todos os conjuntos de arquivos grandes são listados após alguns segundos, em vez de vários minutos, e o SpaceTide continua comparando-os integralmente enquanto você observa. A opção **Arquivo menor → Comparar conteúdo completo** desativada encerra a pesquisa naquele ponto. Uma cópia ainda é comparada integralmente antes de ser excluída.
- A janela continua respondendo rapidamente enquanto **Duplicados** pesquisa uma unidade inteira, por mais cópias que encontre. A lista mantém a posição enquanto novos resultados aparecem.
- Em Duplicados, o campo **Menor arquivo** tem a opção **Qualquer tamanho** para incluir até os menores arquivos.
- A nova função de busca por arquivos duplicados ignora os arquivos que não foram modificados, e agora funciona em todas as unidades NTFS.
- Excluir uma pasta de forma definitiva é mais rápido quando todos os seus arquivos estão organizados em uma única pasta, como em um projeto descompactado. Cada arquivo ainda é verificado antes de ser excluído.
- **Recuperar** localiza arquivos de música e GZIP no espaço livre de um disco de forma mais rápida. Antes, ele lia cada arquivo duas vezes: uma vez para encontrar o final do arquivo e outra vez para verificar se ele estava íntegro.
- A busca por arquivos duplicados como administrador agora é tão rápida quanto quando não se faz isso. Para muitos arquivos, utilizava um método de leitura que era mais lento na maioria dos computadores.
- O **SpaceTide** abre mais rapidamente e exige menos memória. A janela e a sua última análise ficam disponíveis em menos tempo, inclusive quando você o utiliza para abrir uma pasta no Explorador de Arquivos.
- A página de **Copiar / Mover** tem um desempenho mais rápido em computadores que não possuem placa de vídeo e em conexões de Área de Trabalho Remota.
- Os **arquivos de digitalização salvos e o histórico de desfazer** ocupam menos espaço no seu computador e são abertos tão rapidamente quanto antes.
- **Digitalizações grandes** consomem menos recursos do seu computador. Ao excluir, renomear ou mover vários itens em sequência, o SpaceTide salva a digitalização apenas quando você faz uma pausa, em vez de após cada ação. Listas longas com muitos arquivos selecionados respondem mais rapidamente e exigem menos memória.
- A pesquisa em **Adicionar arquivos ou pastas…** e nas janelas que permitem selecionar unidades e pastas agora também utiliza os resultados de pesquisa salvos, de modo que as correspondências aparecem imediatamente, ao contrário do que acontecia antes com o SpaceTide, que precisava percorrer a unidade.
- Em **"Renomear unidades inteiras"**, a contagem é feita de uma só vez a partir da sua última análise, mesmo com milhões de arquivos. Anteriormente, o SpaceTide relia todas as pastas na unidade e recomeçava sempre que você selecionava ou desmarcava outra unidade. A opção **"Adicionar"** lê apenas o que foi alterado desde a análise.
- Se um arquivo tiver vários nomes (links físicos), você poderá encontrá-lo por qualquer um deles. O tamanho ainda é contado uma só vez e os outros nomes recebem a indicação **Compartilhada**.
- As mensagens que antes eram truncadas ou continham termos técnicos agora são frases completas em linguagem cotidiana, como: “Uma verificação completa foi realizada porque o espaço utilizado na unidade mudou mais do que o esperado”. Em cada lista, a razão pela qual algo não foi copiado, movido, excluído ou restaurado aparece logo abaixo do seu nome.
- Quando uma nova versão é lançada, o cartão correspondente é aberto automaticamente enquanto você estiver usando o SpaceTide. Até agora, apenas o botão **Atualizar** era exibido.
- O **SpaceTide Free** elimina os limites de 100 arquivos e 10 GB. Copie, mova, faça a limpeza e compacte arquivos sem essas restrições. As análises agendadas e o histórico de alterações no disco também são gratuitos. Você pode renomear itens individuais, restaurar itens da Lixeira, encontrar duplicados e visualizar arquivos recuperáveis.
- A **versão paga** permite renomear arquivos em lote, salvar arquivos recuperados após a exclusão permanente e remover cópias extras dos grupos de duplicados ou substituí-las por links físicos. Também inclui integração com a função de colar do Explorador de Arquivos, um comando no menu da Lixeira, alertas de pouco espaço, exportações e linha de comando.
- Ao atualizar o **SpaceTide Free** para a versão paga, o instalador aguarda sua escolha sobre usar o SpaceTide para colar arquivos no Explorador de Arquivos.

### Correções

- Uma cópia para uma unidade que pode ser desconectada só é concluída quando todos os arquivos estiverem nela. Arquivos pequenos em unidades USB e cópias para unidades externas via Thunderbolt, eSATA ou FireWire ainda podem estar em andamento quando o SpaceTide indicar que a operação foi concluída. A opção **Esperar até cada cópia estar na unidade** em **Configurações → Copiar/Mover** agora também aguarda o término da cópia de arquivos pequenos.
- Uma cópia concluída podia aparecer como uma nova tarefa que nunca havia sido iniciada. Agora o **Histórico** distingue a tarefa concluída da próxima lista vazia.
- O **Registro de ações** podia oferecer **Desfazer** mesmo após confirmar que o item já não estava na Lixeira. Agora a opção desaparece quando a ação não está disponível.
- Ao trocar de unidade em **Recuperar**, os resultados da unidade anterior podiam continuar na tela e impedir o uso de **Pesquisar espaço livre**. Agora a opção se aplica à unidade selecionada por inteiro em **Excluídos permanentemente**.
- A visualização da Lixeira não exibe mais os controles para escanear arquivos excluídos permanentemente.
- Uma pesquisa que continha apenas um operador como `video:` podia aparecer como filtro, sem o tempo de pesquisa. Agora são exibidos **Encontrados** e o cronômetro.
- Locais do WSL podiam aparecer como destinos de cópia. Agora o SpaceTide os trata como locais somente leitura, inclusive ao renomear, excluir, mover e remover duplicados.
- Mudar a configuração de **Por nível de pasta** nas Configurações pode fazer com que a parte inferior da página fique fora do campo de visão. A posição da barra de rolagem agora se ajusta quando as cores dos níveis desaparecem.
- Depois de clicar em **Pausar**, o número de cópias extras ainda aumentava por algum tempo.
- Após uma pesquisa para identificar duplicatas, a lista pode começar no meio, e, com muitos arquivos em cores diferentes, a legenda abaixo do mapa pode omitir o tipo mais comum.
- Quando uma cópia ou movimentação exige permissões de administrador, o SpaceTide solicita essas permissões e, em seguida, executa a operação automaticamente. Anteriormente, ele encaminhava a tarefa para o Explorador de Arquivos ou oferecia a opção de reiniciar o sistema. Agora, isso ocorre quando você cola arquivos no Explorador de Arquivos, no **Gerenciador de arquivos** e na seção de **Uso do disco**, e também ao usar as opções de **Copiar / Mover**, mesmo que apenas alguns dos arquivos precisem dessas permissões. Uma nova pasta, uma imagem colada e arquivos extraídos de um arquivo podem ser movidos para uma pasta como a pasta Arquivos de Programas da mesma forma. Ao cortar um arquivo protegido, antes o arquivo original permanecia com a razão incorreta.
- Depois que o SpaceTide alterou algo por conta própria, como arquivos excluídos ou uma Lixeira esvaziada, a próxima operação de **Atualizar** poderia ler todo o disco novamente. Em um disco rígido grande, isso levava cerca de meio minuto. Agora, ele lê apenas o que foi alterado, como faz em outros momentos, inclusive quando você fecha o SpaceTide após a alteração e o reinicia.
- Uma pesquisa com uma expressão regular pode resultar em “O padrão leva muito tempo para ser aplicado a alguns nomes”, quando os nomes são muito longos, como nos arquivos do Windows. Atualmente, esses nomes são pesquisados como qualquer outro, e de forma significativamente mais rápida.
- Mover milhares de arquivos individuais para outra pasta na mesma unidade pode levar minutos. Agora, leva apenas alguns segundos, e a função **Desfazer** dessa operação é duas vezes mais rápida.
- Usar **Ctrl+Z** logo depois de copiar, criar uma pasta ou excluir algo permanentemente podia desfazer uma ação anterior, como uma movimentação. Agora o atalho se aplica apenas à última ação. O botão **Desfazer** continua disponível para a ação anterior.
- Um disco pode ser verificado duas vezes simultaneamente, por exemplo, usando a função **Atualizar** ou um botão na tela de **Visão geral** enquanto uma verificação está em andamento. Agora, cada disco é lido por uma única verificação por vez. Os outros discos são ignorados ou aguardam sua vez.
- As **alterações no disco** não foram detectadas em cada atualização. Agora, cada análise e atualização conta, seja de uma unidade, uma pasta ou várias delas, e você pode comparar qualquer par entre elas.
- Uma verificação agendada de uma unidade não alcançou **Este Computador** ou outro grupo ao qual a unidade pertence, portanto, as **Alterações no disco** mostraram que não há nada de novo. Agora, ela está atualizada por conta própria, tanto enquanto você a examina quanto após uma reinicialização.
- Um disco inativo ou um disco virtual pode estar faltando em uma janela de seleção aberta. A lista agora verifica se há letras de unidade que aparecem sem uma notificação do Windows. **Atualizar** ou pressionar **F5** atualiza a lista de discos sem perder suas seleções.
- Com todas as unidades agendadas, o SpaceTide lê as unidades duas vezes e você também pode escanear todas elas juntas, como ao usar **Este Computador**. Cada unidade é lida uma vez agora.
- Os avisos sobre um disco que está ficando cheio também são exibidos para discos que são verificados em conjunto.
- As análises programadas com a janela fechada demoravam muito mais do que com ela aberta e mantinham o processador em constante atividade. Agora, elas são várias vezes mais rápidas e ainda assim não atrapalham o que você está fazendo.
- As **análises agendadas** mostravam as próximas três datas, mesmo quando nenhuma unidade era selecionada. Agora, o programa indica o que está faltando.
- Na seção **Visão geral**, consta que todos os discos de um grupo são verificados quando um deles é. Cada um agora tem seu próprio tempo de verificação.
- Uma análise de vários discos foi denominada **Análise padrão** no **Histórico de análises** assim que um deles foi lido dessa forma, como o Google Drive. Agora, aparece como **Análise rápida e padrão**.
- Uma unidade foi analisada inicialmente sem privilégios de administrador e permaneceu com a análise Padrão mais lenta em cada atualização, mesmo quando o SpaceTide foi executado como administrador posteriormente. A próxima atualização agora utiliza a análise Rápida e permanece com ela. O **histórico de análises** indica por que uma análise foi realizada no modo Padrão.
- O SpaceTide poderia ser fechado automaticamente quando a janela alterasse seu tamanho enquanto a função **Limpeza** estivesse medindo um item novamente.
- O SpaceTide permanecia aberto exibindo uma mensagem de erro quando o Windows encerrava a sessão ou quando uma atualização era instalada, enquanto exibia uma pergunta sobre o que fazer ao fechá-lo.
- Quando você colava várias vezes no Explorador de Arquivos, uma das operações de colagem, realizada rapidamente, podia não aparecer na lista de transferências e abrir em uma janela separada.
- Duas atualizações consecutivas, sem reiniciar o Windows entre elas, podem trazer de volta uma funcionalidade mais antiga do processo de cópia no Explorador de Arquivos, que seria reativada na reinicialização. A configuração atual impede que isso aconteça.
- O SpaceTide foi lançado originalmente em inglês, mesmo que você tenha selecionado outro idioma durante a instalação. Agora, ele abre no idioma que você escolheu.
- Os **tipos de arquivo** incluem o arquivo de página e o arquivo de hibernação do Windows, classificados como **programas**, ou todos os drivers, classificados como **sistema**. Cada um é contabilizado no local correto, conforme indicado no mapa ao lado.
- No mapa, ao clicar em **Excluir**, a pasta com os arquivos listados é aberta, mas o sistema permanece nela mesmo quando a lista está vazia novamente. Agora, ele volta a exibir todos os arquivos.
- Depois de abrir a opção **Alterações no disco**, selecionar um novo tema deixou algumas cores do tema anterior em outras páginas.
- Em árabe, persa e urdu, a porcentagem exibida na seção **Visão geral** era difícil de ler, pois a linha que a atravessava coincidia com a superfície.
- A função **Saúde do disco** agora lê discos rígidos e SSDs SATA na maioria dos gabinetes USB e dispositivos com vários compartimentos (DAS), exibindo sua temperatura e os valores SMART. Para esses discos, o SpaceTide precisa ser executado com privilégios de administrador.
- Após uma análise rápida, o SpaceTide confundia arquivos e pastas do OneDrive, Dropbox e Box com links. Por isso, os arquivos eram ignorados ao movê-los para outra unidade, e as pastas não podiam ser renomeadas.
- Ao excluir um dos nomes de um arquivo com vários nomes (links físicos), o tamanho do arquivo desaparecia na atualização seguinte. Agora o tamanho aparece ao lado do nome restante.
- A função **Renomear** poderia ignorar um arquivo cujo nome muda apenas entre letras maiúsculas e minúsculas, quando outro arquivo já possui o mesmo nome.
- No gerenciador de arquivos, clicar no painel recolhido de **Pré-visualização** não muda mais o painel ativo.
- No gerenciador de arquivos, as imagens de uma galeria de fotos podiam ser transformadas em ícones simples quando o painel mudava de tamanho.
- Em russo, ucraniano, polonês, tcheco, eslovaco, sérvio, croata e romeno, os substantivos após números agora aparecem na forma correta. Em russo, por exemplo, aparece “3 файла” em vez de “3 файлов”.
- Ao analisar o espaço livre de uma unidade, **Recuperar** não trava mais ao encontrar um arquivo ZIP danificado.
- Nos resultados de pesquisa, os arquivos com datas futuras que apareciam nos períodos de "**Últimos 7 dias**" e "**Últimos 30 dias**" (e períodos semelhantes) não são mais exibidos.
- Ao comparar o conteúdo de duas pastas, um arquivo que não pôde ser lido foi listado como **Alterado**. O SpaceTide informa agora que ele não pôde ser lido.
- Se o SpaceTide não conseguisse acessar o registro dos testes de velocidade por um momento, o próximo teste iniciaria um novo registro e os resultados anteriores seriam perdidos. Agora, eles são armazenados.
- A quantidade de espaço disponível em um disco que está quase cheio pode ser visualizada em todos os temas. Nos temas claros e no tema de alto contraste, a informação era exibida em texto escuro sobre um fundo escuro no disco selecionado.
- A pré-visualização do gerenciador de arquivos nas Configurações agora se adapta a janelas estreitas, mesmo com uma coluna de Nomes larga.

[SpaceTide](../readme/README.pt.md) · [English](../../CHANGELOG.md)
