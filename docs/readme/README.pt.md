<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <strong>Português (Brasil)</strong> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <a href="README.ja.md">日本語</a> |
  <a href="README.ko.md">한국어</a> |
  <a href="README.vi.md">Tiếng Việt</a> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>Esta página é uma tradução do <a href="../../README.md">README em inglês</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Avise-nos sobre um erro</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Seu disco está cheio. Veja o motivo em segundos.

Um app rápido e bonito para os discos do seu PC com Windows. Ele mostra o que está ocupando espaço, acha qualquer arquivo em cerca de um milissegundo, limpa a tralha e ainda copia, renomeia e recupera arquivos.

<a href="https://www.spacetide.app/pt/get"><img src="images/pt/button-free.svg" width="250" alt="Baixar grátis" /></a>
<a href="https://www.spacetide.app/pt/get"><img src="images/pt/button-full.svg" width="250" alt="Leve o app completo, $10 uma única vez" /></a>

[Site](https://www.spacetide.app/pt/) &nbsp;·&nbsp; [O que ele faz](#tour) &nbsp;·&nbsp; [Quão rápido](#speed) &nbsp;·&nbsp; [Grátis ou completo](#free) &nbsp;·&nbsp; [Compile você mesmo](#build) &nbsp;·&nbsp; [Guia do usuário](../user-guide.md)

<sub>Windows 7 SP1 a 11, 64 bits &nbsp;·&nbsp; [Licença FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [Doe pelo PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![O SpaceTide mostra um disco cheio como um mapa, abre a maior pasta e transforma o mapa em outros gráficos](../screenshots/tour.webp)

<p align="center"><strong>Sem anúncios. Sem conta. Suas análises ficam no seu PC.</strong></p>

<a id="speed"></a>

## Rápido, e nós medimos

<img src="images/pt/speed-small-files.svg" alt="Copiar 10.000 arquivos pequenos: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/pt/speed-large-file.svg" alt="Copiar um arquivo de 5 GB: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/pt/speed-scan.svg" alt="Mapear um disco de 3,3 TB: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Qualquer arquivo em cerca de um milissegundo.** A cada letra que você digita, o SpaceTide percorre os nomes de 3 milhões de arquivos em 1,7 ms.

**O mais rápido em 10 de 12 testes de cópia** contra Windows, Robocopy, TeraCopy e FastCopy. E ainda renomeia 20.000 arquivos em 0,43 s.

Tempos medianos em um único PC: Windows 11, Ryzen 9 9950X3D, SSDs Samsung 990 PRO e Crucial T705. A análise foi medida com o SpaceTide Free 1.4.0. O tempo da cópia só termina quando todos os arquivos estão no disco. Windows é a cópia do próprio Explorador de Arquivos, sem a janela dele, e o Robocopy rodou com a mais rápida de quatro configurações. Com os seus discos e arquivos, os tempos serão outros.

[Todos os resultados de cópia, inclusive aqueles em que não vencemos](../copy-benchmarks.md) &nbsp;·&nbsp; [Todos os resultados de análise](../benchmarks.md) &nbsp;·&nbsp; [Gráficos no site](https://www.spacetide.app/pt/benchmarks)

<a id="uses"></a>

## O que você vai fazer com ele?

- **O jogo novo precisa de 80 GB hoje à noite.** Abra **Maiores arquivos**, e as gravações esquecidas e os instaladores antigos entram em fila, do maior para o menor. **Apps e jogos** mostra quanto cada jogo ocupa de verdade e remove os que você já zerou.
- **“Mês passado este disco estava meio vazio.”** **Alterações** compara duas análises e mostra quais pastas cresceram, e quanto.
- **400 GB precisam ir para o SSD novo.** Cole no Explorador de Arquivos e o SpaceTide assume: velocidade máxima, dá para pausar e continuar, e cada arquivo é lido de volta antes de um original ser removido.
- **Você precisa de um arquivo entre dois milhões.** Digite `*.mp4 size:>1gb` e ele aparece antes de você terminar a linha.
- **4.000 fotos de férias chamadas IMG_0001.** **Renomear** põe datas, lugares e números nelas. Você vê cada nome novo antes, e dá para desfazer tudo.
- **Três backups das mesmas fotos.** **Duplicados** compara o que está dentro dos arquivos, não só os nomes, e mostra quanto espaço você ganha de volta.
- **Você apagou a pasta errada.** **Recuperar** procura por ela e diz quais arquivos ainda estão inteiros.
- **Este SSD está se desgastando?** **Saúde do disco** responde em palavras simples e testa a velocidade dele em menos de meio minuto.

<a id="tour"></a>

## Faça o tour

### Quinze jeitos de ver seu disco

Quanto maior o bloco, mais espaço ele ocupa. Aponte, role para dar zoom, clique para abrir. Veja um gráfico ou quatro de uma vez: todos acompanham a pasta em que você está.

![Um treemap, um sunburst, bolhas, um gráfico de fluxo, uma pizza 3D e um gráfico de pingentes do mesmo disco, um depois do outro](../screenshots/charts.webp)

### Achar qualquer arquivo em cerca de um milissegundo

Com o disco já analisado, digite algumas letras de um nome e a lista aparece antes de o seu dedo sair da tecla. Acrescente um tamanho, uma data ou um tipo e mande o que achou para Renomear, Copiar / Mover ou Excluir.

![A cada letra digitada sobram menos resultados, e o mapa se acende onde eles estão](../screenshots/search-typing.webp)

### Limpar a tralha e ver o espaço voltar

**Limpeza** encontra caches, arquivos de atualizações antigas e sobras, diz o que é cada coisa e só exclui o que você marcar.

![A Limpeza remove caches um por um enquanto o espaço livre do disco cresce](../screenshots/cleaning.webp)

### Renomear milhares de arquivos de uma só vez

Empilhe regras para datas, números, dados de fotos e tags de músicas. Cada nome novo aparece na tela antes de qualquer coisa acontecer, e depois dá para voltar atrás em tudo.

![Nomes de câmera viram nomes com data e número enquanto uma regra é digitada](../screenshots/renaming.webp)

### Copiar e mover em velocidade máxima

No app ou com Ctrl+V no Explorador de Arquivos. Ponha quanto quiser na fila, pause o que quiser e deixe o app conferir cada cópia.

![A página Copiar / Mover: o que vai, quanto espaço ocupa e quanto sobra no outro disco](../screenshots/copying.webp)

### E as ferramentas para todo o resto

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Os maiores arquivos de um disco, filtrados para vídeos antigos, e onde eles estão" width="100%"><br>
    <strong>Maiores arquivos.</strong> Os maiores arquivos do disco, por tipo, idade ou nome. Uma olhada e você já sabe o que pode ir embora.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="O espaço usado ao longo de oito semanas e as pastas que cresceram" width="100%"><br>
    <strong>Alterações.</strong> Veja quais pastas cresceram e quando. As análises agendadas avisam você antes de o disco encher.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Arquivos com cópias em dois discos, e onde estão as cópias" width="100%"><br>
    <strong>Duplicados.</strong> Arquivos que você tem em dobro e pastas inteiras parecidas. Sempre fica uma cópia de cada.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Apps e jogos pelo espaço que ocupam, cada um com um botão Desinstalar" width="100%"><br>
    <strong>Apps e jogos.</strong> O tamanho real dos seus jogos da Steam, da Epic e da Battle.net e de todos os apps, e um botão para desinstalar.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Arquivos excluídos encontrados em um disco, cada um com seu estado" width="100%"><br>
    <strong>Recuperar.</strong> Busca arquivos excluídos na Lixeira, no próprio disco e nos pontos de restauração do Windows, e confere cada um antes.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Temperatura, desgaste e velocidade de três discos, com um veredito para cada um" width="100%"><br>
    <strong>Saúde do disco.</strong> Temperatura, desgaste e velocidade, o que significam e o que fazer a respeito.
  </td>
</tr>
</table>

### 28 temas, ou crie o seu

Escuros, claros, chamativos ou calmos. Escolha as cores dos gráficos, as fontes, os ícones e as barras de progresso, organize as páginas e use o app em 25 idiomas.

![A mesma janela em onze temas, um depois do outro](../screenshots/themes.webp)

<details>
<summary><strong>Tudo o mais que o app tem</strong></summary>

- **Excluir** manda arquivos para a Lixeira, apaga de vez ou sobrescreve antes de apagar. No próprio Windows ele não mexe.
- **Pastas fixadas** a um clique, de Ctrl+1 a Ctrl+9.
- **Tarefas** mostra tudo o que está rodando ou esperando. Pause, pare ou mude a ordem.
- **Registro de ações** guarda cada cópia, movimentação, renomeação e exclusão, e desfaz o que pode ser desfeito. **Histórico de análises** guarda as suas análises.
- **Comprimir** jogos e pastas para ganhar espaço de volta sem apagar nada.
- **Permissões** de um arquivo ou de uma pasta inteira, exportadas para CSV, Excel, HTML ou texto.
- **Teclado para tudo**: teclas de função, setas para percorrer os gráficos e três conjuntos de atalhos. O F1 mostra todos eles.
- Discos **Linux (WSL)**, **exFAT** e **FAT**, e pastas de rede.
- **Exportações** de análises, resultados de pesquisa e gráficos para CSV e PNG.
- **Cores para daltônicos**, um tema de alto contraste, texto maior, e árabe, persa e urdu da direita para a esquerda.
- **Uma linha de comando** para scripts:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

O [guia do usuário](../user-guide.md) mostra cada página com exemplos. Alguma tradução soou estranha? [Avise a gente](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## O único aplicativo de que suas unidades vão precisar

| Para | Muita gente instala | O SpaceTide tem |
| --- | --- | --- |
| Ver o que está enchendo um disco | WinDirStat, WizTree ou TreeSize | **Explorar**, quinze gráficos de uma só análise |
| Copiar e mover em velocidade máxima | TeraCopy ou FastCopy | **Copiar / Mover**, também com Ctrl+V no Explorador de Arquivos |
| Achar qualquer arquivo enquanto você digita | Everything | A caixa de pesquisa de **Explorar** |
| Renomear milhares de arquivos | Bulk Rename Utility | **Renomear**, com prévia e desfazer |
| Trazer de volta arquivos apagados | Recuva | **Recuperar** |
| Verificar a saúde de um disco | CrystalDiskInfo | **Saúde do disco** |

Tudo isso em um único download de 6,4 MB.

<a id="free"></a>

## Comece grátis. Pague uma vez se quiser tudo.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Analisar todos os discos, todos os quinze gráficos, todos os 28 temas | ✅ | ✅ |
| Pesquisar, Maiores arquivos, Duplicados, Alterações, Saúde do disco | ✅ | ✅ |
| Renomear e restaurar | 100 arquivos por vez | ✅ Sem limites |
| Copiar e mover | 100 arquivos, 10 GB por vez | ✅ Sem limites |
| Limpar, comprimir e remover duplicados | 10 GB por vez | ✅ Sem limites |
| Excluir, desinstalar e desfazer | ✅ | ✅ |
| Copiar, mover e colar no Explorador de Arquivos | | ✅ |
| Análises agendadas, exportações, linha de comando | | ✅ |
| Preço | $0 | $10 uma única vez, com atualizações grátis |

<div align="center">

<a href="https://www.spacetide.app/pt/get"><img src="images/pt/button-free.svg" width="250" alt="Baixar grátis" /></a>
<a href="https://www.spacetide.app/pt/get"><img src="images/pt/button-full.svg" width="250" alt="Leve o app completo, $10 uma única vez" /></a>

</div>

Use em todos os PCs que você tiver e, se não for a sua praia, você tem 30 dias para pegar seu dinheiro de volta. O código-fonte é público, então você também pode [compilar o app completo por conta própria](#build) de graça.

## Cuidadoso com seus arquivos

- **Suas análises ficam no seu PC.** Sem conta e sem anúncios. O app pergunta ao spacetide.app se saiu uma versão mais nova, e dá para desativar isso. [O que ele envia nessa hora](https://www.spacetide.app/pt/privacy)
- **Você vê antes de acontecer.** Toda exclusão, renomeação e limpeza mostra no que vai mexer, e os arquivos excluídos vão para a Lixeira, a menos que você diga o contrário. “Limpeza” remove de vez os itens que você aprovar.
- **O original sai por último.** Ao mover para outro disco, cada arquivo novo é lido de volta antes de o antigo ser removido.
- **Mudou de ideia?** Renomeações e movimentações podem ser desfeitas no registro de ações.
- **Downloads assinados.** A Zitah LLC assina cada versão, e cada download mostra seu SHA-256.

## Vindo de outra ferramenta?

<details>
<summary>O que o SpaceTide acrescenta ao WizTree, WinDirStat, TreeSize, Everything e outros</summary>

| Se você usa | O SpaceTide acrescenta |
| --- | --- |
| [WizTree](https://www.spacetide.app/pt/wiztree-alternative) | Comparar duas análises, achar duplicados pelo conteúdo e ver o disco em quinze gráficos. |
| [WinDirStat](https://www.spacetide.app/pt/windirstat-alternative) | Ver quais pastas cresceram entre duas análises e depois mover ou renomear de uma só vez o que você achou. |
| [TreeSize](https://www.spacetide.app/pt/treesize-alternative) | Histórico de análises, duplicados, permissões, análises agendadas e linha de comando em um só app de $10, em casa e no trabalho. |
| [SpaceSniffer](https://www.spacetide.app/pt/spacesniffer-alternative) | Mais quatorze gráficos além do treemap, uma lista ordenada ao lado e análises que você pode comparar depois. |
| [Everything](https://www.spacetide.app/pt/everything-search-alternative) | O tamanho ao lado de cada resultado, em que parte do disco ele está, e renomear ou mover todos os resultados de uma vez, com desfazer. |
| [Bulk Rename Utility](https://www.spacetide.app/pt/bulk-rename-utility-alternative) | Regras na ordem que você quiser, com prévia de cada etapa, arquivos vindos de uma pesquisa no disco inteiro e desfazer depois. |
| [Recuva](https://www.spacetide.app/pt/recuva-alternative) | Cada arquivo é conferido antes de ser dado como completo, e os pontos de restauração do Windows são mais um lugar para procurar. |
| [CrystalDiskInfo](https://www.spacetide.app/pt/crystaldiskinfo-alternative) | Um veredito com o motivo, conselhos sobre o que fazer e um teste de velocidade, sem direitos de administrador. |
| [CCleaner](https://www.spacetide.app/pt/ccleaner-alternative) | Cada item explicado antes de ir embora, sem limpador de registro, sem serviço em segundo plano, sem assinatura. |

O que dizemos sobre outras ferramentas vem dos sites delas. As [páginas de comparação](https://www.spacetide.app/pt/compare) citam as fontes e dizem onde cada ferramenta é a melhor escolha. Achou um erro? [Avise a gente](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Requisitos

Do Windows 7 SP1 ao Windows 11, x64, com [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Para copiar com o SpaceTide no Explorador de Arquivos, você precisa do Windows 10 (build 19041 ou mais recente) ou do Windows 11. O SpaceTide inicia sem direitos de administrador e oferece reiniciar com eles para a análise mais rápida de um disco inteiro.

<a id="build"></a>

## Compile você mesmo

**Assim você compila o app completo de graça.** Você só precisa do Windows e das ferramentas de compilação da Microsoft.

1. Instale o [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) com **.NET desktop development** selecionado.
2. Escolha **Code → Download ZIP** acima. Extraia o arquivo e abra **Spacetide.sln**.
3. Selecione **Release** na barra de ferramentas. Escolha **Build → Build Solution** (Ctrl+Shift+B).
4. Abra `src\Spacetide\bin\Release\SpaceTide.exe` na pasta extraída.

Outras formas de compilar, a estrutura do projeto e o empacotamento estão no [README em inglês](../../README.md#build).

## Saiba mais

- [Guia do usuário](../user-guide.md): cada página do app, com exemplos
- [Como o SpaceTide funciona](../how-it-works.md): a análise rápida, o diário de alterações, a verificação de cópias, a recuperação e a saúde do disco
- [Benchmarks](../benchmarks.md) e [benchmarks de cópia](../copy-benchmarks.md): os resultados e o que foi usado
- [Registro de alterações](../../CHANGELOG.md): o que mudou em cada versão
- [Como contribuir](../../CONTRIBUTING.md): o mapa do código-fonte, compilação, testes e capturas de tela
- [Relatos de segurança e privacidade](../../SECURITY.md): como relatar um problema em particular

## Apoie o SpaceTide

Se o SpaceTide economiza o seu tempo, [doe pelo PayPal o quanto ele vale para você](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Você escolhe o valor. [Feedback e relatos de bugs](https://github.com/zitahdev/SpaceTide/issues) também ajudam.

## Política de assinatura de código

A Zitah LLC assina os downloads do SpaceTide para Windows, incluindo o SpaceTide Free. A [política de lançamento](../RELEASING.md) explica quem revisa o código-fonte, como os downloads são compilados e como conferir uma assinatura.

## Licença

O código-fonte do SpaceTide é público sob a [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Você pode ler, compilar, alterar e usar em casa ou no trabalho, mas não vender nem oferecer em um produto comercial concorrente. Cada versão também passa a ter licença MIT dois anos depois de sair. As licenças do ícone, do xxHash e do ChainHash estão nos [avisos de terceiros](../../THIRD-PARTY-NOTICES.txt).
