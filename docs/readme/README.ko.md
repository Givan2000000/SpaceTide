<p align="center">
  <a href="../../README.md">English</a> |
  <a href="README.de.md">Deutsch</a> |
  <a href="README.es.md">Español</a> |
  <a href="README.fr.md">Français</a> |
  <a href="README.it.md">Italiano</a> |
  <a href="README.nl.md">Nederlands</a> |
  <a href="README.pl.md">Polski</a> |
  <a href="README.pt.md">Português (Brasil)</a> |
  <a href="README.sv.md">Svenska</a> |
  <a href="README.cs.md">Čeština</a> |
  <a href="README.tr.md">Türkçe</a> |
  <a href="README.ru.md">Русский</a> |
  <a href="README.uk.md">Українська</a> |
  <a href="README.zh.md">简体中文</a> |
  <a href="README.ja.md">日本語</a> |
  <strong>한국어</strong> |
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

<p align="center"><sub>이 페이지는 <a href="../../README.md">영어 README</a>를 번역한 것입니다. <a href="https://github.com/zitahdev/SpaceTide/issues">오류를 발견하면 알려 주세요</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### 드라이브가 가득 찼나요? 몇 초면 이유가 보입니다.

Windows PC의 드라이브를 위한 빠르고 아름다운 앱입니다. 무엇이 공간을 차지하는지 보여 주고, 어떤 파일이든 약 1밀리초 만에 찾아내고, 쓸모없는 파일을 치워 줍니다. 파일 복사, 이름 바꾸기, 복구까지 다 됩니다.

<a href="https://www.spacetide.app/ko/get"><img src="images/ko/button-free.svg" width="250" alt="무료 다운로드" /></a>
<a href="https://www.spacetide.app/ko/get"><img src="images/ko/button-full.svg" width="250" alt="전체 버전 받기, $10 한 번 결제" /></a>

[웹사이트](https://www.spacetide.app/ko/) &nbsp;·&nbsp; [주요 기능](#tour) &nbsp;·&nbsp; [얼마나 빠른가](#speed) &nbsp;·&nbsp; [무료 또는 전체 버전](#free) &nbsp;·&nbsp; [직접 빌드하기](#build) &nbsp;·&nbsp; [사용자 가이드](../user-guide.md)

<sub>Windows 7 SP1부터 11까지, 64비트 &nbsp;·&nbsp; [FSL-1.1-MIT 라이선스](../../LICENSE.md) &nbsp;·&nbsp; [PayPal로 후원하기](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide가 가득 찬 드라이브를 지도로 보여 주고, 가장 큰 폴더를 연 다음, 지도를 다른 차트로 바꾸는 모습](../screenshots/tour.webp)

<p align="center"><strong>광고 없음. 계정 없음. 스캔 결과는 내 PC에 그대로.</strong></p>

<a id="speed"></a>

## 빠릅니다. 직접 측정했습니다

<img src="images/ko/speed-small-files.svg" alt="작은 파일 10,000개 복사: SpaceTide 0.57 s, Robocopy 1.07 s, FastCopy 1.85 s, TeraCopy 2.79 s, Windows 11.17 s" width="100%" />

<img src="images/ko/speed-large-file.svg" alt="5 GB 파일 하나 복사: SpaceTide 1.31 s, FastCopy 1.46 s, Robocopy 1.51 s, Windows 2.21 s, TeraCopy 3.43 s" width="100%" />

<img src="images/ko/speed-scan.svg" alt="3.3 TB 드라이브 스캔: SpaceTide 1.41 s, WizTree 6.56 s, WinDirStat 7.29 s, TreeSize Free 23.72 s" width="100%" />

**어떤 파일이든 약 1밀리초 만에.** 글자를 하나 칠 때마다 SpaceTide는 파일 300만 개의 이름을 1.7 ms 만에 훑습니다.

**복사 테스트 12개 중 10개에서 1등.** 상대는 Windows, Robocopy, TeraCopy, FastCopy였습니다. 파일 20,000개의 이름도 0.43 s 만에 바꿉니다.

모두 PC 한 대에서 측정한 중앙값입니다. 사용한 환경은 Windows 11, Ryzen 9 9950X3D, Samsung 990 PRO와 Crucial T705 SSD입니다. 스캔 시간은 SpaceTide Free 1.4.0으로 쟀습니다. 복사 시간은 모든 파일이 드라이브에 기록될 때까지 쟀습니다. Windows는 파일 탐색기 자체의 복사를 창 없이 실행한 결과이고, Robocopy는 네 가지 설정 중 가장 빠른 설정으로 실행했습니다. 드라이브와 파일이 다르면 시간도 달라집니다.

[모든 복사 결과, 1등을 놓친 것까지](../copy-benchmarks.md) &nbsp;·&nbsp; [모든 스캔 결과](../benchmarks.md) &nbsp;·&nbsp; [웹사이트의 차트](https://www.spacetide.app/ko/benchmarks)

<a id="uses"></a>

## 어디에 쓰시겠어요?

- **새 게임 때문에 오늘 밤 80 GB가 필요합니다.** **큰 파일**을 열면 잊고 있던 녹화본과 오래된 설치 파일이 큰 것부터 줄지어 나타납니다. **앱 및 게임**은 게임마다 실제로 차지하는 공간을 보여 주고, 다 깬 게임은 바로 제거할 수 있습니다.
- **“지난달만 해도 이 드라이브는 절반이 비어 있었는데.”** **변경 사항**은 두 스캔을 비교해 어떤 폴더가 얼마나 커졌는지 보여 줍니다.
- **400 GB를 새 SSD로 옮겨야 합니다.** 파일 탐색기에서 붙여넣으면 SpaceTide가 넘겨받습니다. 최고 속도로 옮기고, 일시 정지했다가 다시 시작할 수 있고, 모든 파일을 다시 읽어 확인한 뒤에야 원본을 지웁니다.
- **200만 개 중에서 파일 하나가 필요합니다.** `*.mp4 size:>1gb`라고 입력하면 다 치기도 전에 나와 있습니다.
- **IMG_0001 같은 이름의 휴가 사진 4,000장.** **이름 바꾸기**로 날짜, 장소, 번호를 붙이세요. 새 이름을 전부 먼저 확인하고, 나중에 통째로 되돌릴 수도 있습니다.
- **같은 사진의 백업이 세 개.** **중복 파일**은 이름만 보지 않고 파일 속 내용을 비교해, 공간을 얼마나 되찾을 수 있는지 보여 줍니다.
- **엉뚱한 폴더를 삭제했습니다.** **복구**가 그 폴더를 찾아보고, 아직 온전한 파일이 어떤 것인지 알려 줍니다.
- **이 SSD, 수명이 다해 가는 걸까요?** **드라이브 상태**가 쉬운 말로 답해 주고, 30초도 안 되어 속도 테스트까지 마칩니다.

<a id="tour"></a>

## 둘러보기

### 드라이브를 보는 15가지 방법

블록이 클수록 차지하는 공간도 큽니다. 마우스를 올려 보고, 스크롤해 들어가고, 클릭해서 여세요. 차트는 하나만 봐도 되고 네 개를 한꺼번에 봐도 됩니다. 모두 지금 열어 둔 폴더를 따라 움직입니다.

![같은 드라이브를 트리맵, 선버스트, 버블, 흐름 차트, 3D 원형 차트, 아이시클로 차례차례 보여 주는 모습](../screenshots/charts.webp)

### 어떤 파일이든 약 1밀리초 만에 찾기

스캔을 마친 드라이브라면 이름 몇 글자만 치세요. 손가락이 키에서 떨어지기도 전에 목록이 나와 있습니다. 크기, 날짜, 종류를 더해 좁힌 다음, 찾은 파일을 이름 바꾸기, 복사 / 이동, 삭제로 바로 보내세요.

![글자를 칠 때마다 검색 결과가 줄어들고, 지도에서 그 위치가 환하게 표시되는 모습](../screenshots/search-typing.webp)

### 쓸모없는 파일을 치우고 공간이 돌아오는 걸 지켜보세요

**정리**는 캐시, 오래된 업데이트 파일, 남은 찌꺼기를 찾아내 하나하나 무엇인지 알려 주고, 직접 표시한 것만 삭제합니다.

![정리가 캐시를 하나씩 지우는 동안 드라이브의 여유 공간이 늘어나는 모습](../screenshots/cleaning.webp)

### 수천 개 파일의 이름을 한 번에 바꾸기

날짜, 번호, 사진 정보, 노래 태그 규칙을 차곡차곡 쌓으세요. 실제로 바꾸기 전에 모든 새 이름이 화면에 보이고, 나중에 전부 되돌릴 수도 있습니다.

![규칙을 입력하는 동안 카메라가 붙인 이름이 날짜와 번호가 들어간 이름으로 바뀌는 모습](../screenshots/renaming.webp)

### 최고 속도로 복사하고 이동하기

앱 안에서도, 파일 탐색기의 Ctrl+V로도 됩니다. 원하는 만큼 대기열에 넣고, 어떤 작업이든 일시 정지하고, 모든 복사본을 검증할 수 있습니다.

![복사 / 이동 페이지: 무엇을 보내는지, 공간을 얼마나 차지하는지, 다른 드라이브에 얼마나 남는지](../screenshots/copying.webp)

### 그 밖의 모든 일을 위한 도구까지

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="드라이브의 가장 큰 파일 중 오래된 동영상만 걸러 낸 목록과 그 위치" width="100%"><br>
    <strong>큰 파일.</strong> 드라이브에서 가장 큰 파일을 종류, 오래된 정도, 이름으로 살펴봅니다. 한 번만 훑어봐도 무엇을 지워도 되는지 알 수 있습니다.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="8주간의 사용 공간과 커진 폴더" width="100%"><br>
    <strong>변경 사항.</strong> 어떤 폴더가 언제 커졌는지 보입니다. 스캔을 예약해 두면 드라이브가 가득 차기 전에 경고해 줍니다.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="두 드라이브에 복사본이 있는 파일과 그 복사본의 위치" width="100%"><br>
    <strong>중복 파일.</strong> 두 번 저장된 파일과 내용이 비슷한 폴더를 통째로 찾습니다. 무엇이든 하나는 반드시 남습니다.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="차지하는 공간 순으로 정렬된 앱과 게임, 항목마다 설치 제거 버튼" width="100%"><br>
    <strong>앱 및 게임.</strong> Steam, Epic, Battle.net 게임과 모든 앱의 실제 크기, 그리고 바로 제거하는 버튼까지.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="드라이브에서 찾은 삭제된 파일과 각 파일의 상태" width="100%"><br>
    <strong>복구.</strong> 휴지통, 드라이브 자체, Windows 복원 지점에서 삭제된 파일을 찾고, 하나하나 먼저 검사합니다.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="드라이브 세 개의 온도, 마모도, 속도와 각각의 판정" width="100%"><br>
    <strong>드라이브 상태.</strong> 온도, 마모도, 속도가 무엇을 뜻하는지, 그리고 어떻게 하면 되는지 알려 줍니다.
  </td>
</tr>
</table>

### 28가지 테마, 아니면 나만의 테마

어둡게, 밝게, 화려하게, 차분하게. 차트 색, 글꼴, 아이콘, 진행률 표시줄을 고르고, 페이지를 원하는 대로 배치하고, 25개 언어로 사용하세요.

![같은 창을 열한 가지 테마로 차례차례 보여 주는 모습](../screenshots/themes.webp)

<details>
<summary><strong>앱의 그 밖의 모든 기능</strong></summary>

- **삭제**: 파일을 휴지통으로 보내거나, 완전히 지우거나, 먼저 덮어쓴 뒤 지웁니다. Windows 자체는 건드리지 않습니다.
- **고정된 폴더**: 클릭 한 번이나 Ctrl+1부터 Ctrl+9까지의 단축키로 엽니다.
- **작업**: 실행 중이거나 대기 중인 모든 것을 보여 줍니다. 일시 정지, 중지, 순서 변경도 됩니다.
- **작업 로그**: 모든 복사, 이동, 이름 바꾸기, 삭제를 기록하고, 되돌릴 수 있는 작업은 되돌려 줍니다. **스캔 기록**: 지난 스캔을 보관합니다.
- **압축**: 게임과 폴더를 압축해, 아무것도 지우지 않고 공간을 되찾습니다.
- **권한**: 파일 하나든 폴더 전체든 확인하고 CSV, Excel, HTML, 텍스트로 내보냅니다.
- **모든 것을 키보드로**: 기능 키, 차트 안을 오가는 화살표 키, 세 가지 단축키 세트. F1을 누르면 전부 나옵니다.
- **Linux (WSL)**, **exFAT**, **FAT** 드라이브와 네트워크 폴더.
- **내보내기**: 스캔, 검색 결과, 차트를 CSV와 PNG로 내보냅니다.
- **색각 이상을 고려한 색상**, 고대비 테마, 더 큰 글자, 그리고 오른쪽에서 왼쪽으로 표시되는 아랍어, 페르시아어, 우르두어.
- **명령줄**: 스크립트용입니다.

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[사용자 가이드](../user-guide.md)는 모든 페이지를 예시와 함께 보여 줍니다. 번역이 어색한가요? [알려 주세요](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## 드라이브에 필요한 앱은 이것 하나뿐

| 하고 싶은 일 | 흔히 설치하는 프로그램 | SpaceTide에서는 |
| --- | --- | --- |
| 무엇이 드라이브를 채웠는지 보기 | WinDirStat, WizTree 또는 TreeSize | **탐색**, 한 번의 스캔으로 15가지 차트 |
| 최고 속도로 복사하고 이동하기 | TeraCopy 또는 FastCopy | **복사 / 이동**, 파일 탐색기의 Ctrl+V로도 |
| 입력하는 즉시 어떤 파일이든 찾기 | Everything | **탐색**의 검색 상자 |
| 수천 개 파일의 이름 바꾸기 | Bulk Rename Utility | **이름 바꾸기**, 미리 보기와 실행 취소 지원 |
| 삭제한 파일 되찾기 | Recuva | **복구** |
| 드라이브 상태 점검하기 | CrystalDiskInfo | **드라이브 상태** |

이 모든 것이 6.4 MB 다운로드 하나에 들어 있습니다.

<a id="free"></a>

## 무료로 시작하세요. 전부 원하면 한 번만 결제하세요.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| 모든 드라이브 스캔, 15가지 차트 전부, 28가지 테마 전부 | ✅ | ✅ |
| 검색, 큰 파일, 중복 파일, 변경 사항, 드라이브 상태 | ✅ | ✅ |
| 이름 바꾸기와 복구 | 한 번에 파일 100개까지 | ✅ 제한 없음 |
| 복사와 이동 | 한 번에 파일 100개, 10 GB까지 | ✅ 제한 없음 |
| 정리, 압축, 중복 파일 제거 | 한 번에 10 GB까지 | ✅ 제한 없음 |
| 삭제, 프로그램 제거, 실행 취소 | ✅ | ✅ |
| 파일 탐색기에서 복사, 이동, 붙여넣기 | | ✅ |
| 예약 스캔, 내보내기, 명령줄 | | ✅ |
| 가격 | $0 | $10 한 번 결제, 업데이트 무료 |

<div align="center">

<a href="https://www.spacetide.app/ko/get"><img src="images/ko/button-free.svg" width="250" alt="무료 다운로드" /></a>
<a href="https://www.spacetide.app/ko/get"><img src="images/ko/button-full.svg" width="250" alt="전체 버전 받기, $10 한 번 결제" /></a>

</div>

본인 PC라면 몇 대에서든 쓸 수 있고, 마음에 들지 않으면 30일 이내에 환불받을 수 있습니다. 소스가 공개되어 있으니 [전체 버전을 직접 빌드](#build)해서 무료로 쓸 수도 있습니다.

## 파일은 조심스럽게 다룹니다

- **스캔 결과는 내 PC에 그대로 남습니다.** 계정도, 광고도 없습니다. 앱은 새 버전이 나왔는지 spacetide.app에 물어보는데, 이 기능은 끌 수 있습니다. [물어볼 때 보내는 정보](https://www.spacetide.app/ko/privacy)
- **실행되기 전에 먼저 보여 줍니다.** 삭제, 이름 바꾸기, 정리는 모두 무엇을 건드릴지 보여 주고, 삭제한 파일은 따로 정하지 않는 한 휴지통으로 갑니다. 정리 페이지는 승인한 항목을 영구적으로 제거합니다.
- **원본은 맨 마지막에 지웁니다.** 다른 드라이브로 옮길 때는 새 파일을 하나하나 다시 읽어 본 뒤에야 이전 파일을 지웁니다.
- **마음이 바뀌었나요?** 이름 바꾸기와 이동은 작업 로그에서 실행 취소할 수 있습니다.
- **서명된 다운로드.** Zitah LLC가 모든 릴리스에 서명하며, 각 다운로드에는 SHA-256이 표시됩니다.

## 다른 도구를 쓰다 오셨나요?

<details>
<summary>WizTree, WinDirStat, TreeSize, Everything 등에 SpaceTide가 더해 주는 것</summary>

| 사용 중인 도구 | SpaceTide가 더해 주는 것 |
| --- | --- |
| [WizTree](https://www.spacetide.app/ko/wiztree-alternative) | 두 스캔을 비교하고, 중복 파일을 내용으로 찾고, 드라이브를 15가지 차트로 볼 수 있습니다. |
| [WinDirStat](https://www.spacetide.app/ko/windirstat-alternative) | 두 스캔 사이에 어떤 폴더가 커졌는지 보고, 찾은 항목은 한 번에 옮기거나 이름을 바꿀 수 있습니다. |
| [TreeSize](https://www.spacetide.app/ko/treesize-alternative) | 스캔 기록, 중복 파일, 권한, 예약 스캔, 명령줄을 $10짜리 앱 하나에 담았습니다. 집에서도 직장에서도 쓸 수 있습니다. |
| [SpaceSniffer](https://www.spacetide.app/ko/spacesniffer-alternative) | 트리맵 말고도 차트가 14가지 더 있고, 바로 옆에 정렬된 목록이 있으며, 스캔은 나중에 비교할 수 있습니다. |
| [Everything](https://www.spacetide.app/ko/everything-search-alternative) | 결과마다 크기와 드라이브에서의 위치가 보이고, 모든 결과의 이름을 한꺼번에 바꾸거나 통째로 옮길 수 있으며, 실행 취소도 됩니다. |
| [Bulk Rename Utility](https://www.spacetide.app/ko/bulk-rename-utility-alternative) | 원하는 순서로 적용하는 규칙과 단계별 미리 보기. 드라이브 전체에서 검색한 파일의 이름도 바꿀 수 있고, 나중에 실행 취소할 수 있습니다. |
| [Recuva](https://www.spacetide.app/ko/recuva-alternative) | 각 파일을 검사한 뒤에야 온전하다고 판정하고, Windows 복원 지점까지 함께 찾아봅니다. |
| [CrystalDiskInfo](https://www.spacetide.app/ko/crystaldiskinfo-alternative) | 이유가 딸린 판정, 어떻게 하면 되는지에 대한 조언, 속도 테스트까지 관리자 권한 없이 됩니다. |
| [CCleaner](https://www.spacetide.app/ko/ccleaner-alternative) | 지우기 전에 모든 항목을 설명합니다. 레지스트리 클리너도, 백그라운드 서비스도, 구독도 없습니다. |

다른 도구에 대한 내용은 각 도구의 자체 웹사이트에서 가져왔습니다. [비교 페이지](https://www.spacetide.app/ko/compare)에는 출처와 각 도구가 더 나은 선택인 경우가 나와 있습니다. 틀린 점을 찾으셨나요? [알려 주세요](https://github.com/zitahdev/SpaceTide/issues).

</details>

## 시스템 요구 사항

Windows 7 SP1부터 Windows 11까지, x64, 그리고 [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)이 필요합니다. 파일 탐색기에서 SpaceTide로 복사하려면 Windows 10(빌드 19041 이상) 또는 Windows 11이 필요합니다. SpaceTide는 관리자 권한 없이 시작하며, 드라이브 전체를 가장 빠르게 스캔할 수 있도록 관리자 권한으로 다시 시작할지 물어봅니다.

<a id="build"></a>

## 직접 빌드하기

**이렇게 하면 전체 버전이 무료로 빌드됩니다.** Windows와 Microsoft의 빌드 도구만 있으면 됩니다.

1. **.NET desktop development**를 선택한 상태로 [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/)를 설치합니다.
2. 위에서 **Code → Download ZIP**을 선택합니다. 압축을 풀고 **Spacetide.sln**을 엽니다.
3. 도구 모음에서 **Release**를 선택합니다. **Build → Build Solution** (Ctrl+Shift+B)을 선택합니다.
4. 압축을 푼 폴더에서 `src\Spacetide\bin\Release\SpaceTide.exe`를 엽니다.

다른 빌드 방법, 프로젝트 구조, 패키징은 [영어 README](../../README.md#build)에 나와 있습니다.

## 더 알아보기

- [사용자 가이드](../user-guide.md): 앱의 모든 페이지를 예시와 함께
- [SpaceTide의 작동 방식](../how-it-works.md): 빠른 스캔, 변경 저널, 복사 검증, 복구, 드라이브 상태
- [벤치마크](../benchmarks.md) 및 [복사 벤치마크](../copy-benchmarks.md): 결과와 사용한 환경
- [변경 로그](../../CHANGELOG.md): 릴리스별 변경 내용
- [기여하기](../../CONTRIBUTING.md): 소스 안내, 빌드, 테스트, 스크린샷
- [보안 및 개인 정보 신고](../../SECURITY.md): 문제를 비공개로 신고하는 방법

## SpaceTide 후원하기

SpaceTide가 시간을 아껴 주었다면, [그 가치만큼 PayPal로 후원해 주세요](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). 금액은 직접 정하면 됩니다. [피드백과 버그 신고](https://github.com/zitahdev/SpaceTide/issues)도 도움이 됩니다.

## 코드 서명 정책

Zitah LLC는 SpaceTide Free를 포함한 SpaceTide의 Windows 다운로드에 서명합니다. [릴리스 정책](../RELEASING.md)은 누가 소스를 검토하는지, 다운로드가 어떻게 빌드되는지, 서명을 어떻게 확인하는지 설명합니다.

## 라이선스

SpaceTide의 소스 코드는 [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md)에 따라 공개되어 있습니다. 집에서든 직장에서든 읽고, 빌드하고, 수정하고, 사용할 수 있지만, 판매하거나 경쟁하는 상용 제품에 담아 제공할 수는 없습니다. 또한 각 릴리스는 출시 2년 후에 MIT 라이선스가 됩니다. 아이콘, xxHash, ChainHash의 라이선스는 [제3자 고지](../../THIRD-PARTY-NOTICES.txt)에 있습니다.
