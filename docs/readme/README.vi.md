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
  <a href="README.ko.md">한국어</a> |
  <strong>Tiếng Việt</strong> |
  <a href="README.id.md">Bahasa Indonesia</a> |
  <a href="README.ms.md">Bahasa Melayu</a> |
  <a href="README.th.md">ไทย</a> |
  <a href="README.hi.md">हिन्दी</a> |
  <a href="README.bn.md">বাংলা</a> |
  <a href="README.ar.md">العربية</a> |
  <a href="README.fa.md">فارسی</a> |
  <a href="README.ur.md">اردو</a>
</p>

<p align="center"><sub>Trang này là bản dịch của <a href="../../README.md">README tiếng Anh</a>. <a href="https://github.com/zitahdev/SpaceTide/issues">Hãy báo cho chúng tôi nếu có lỗi</a>.</sub></p>

<div align="center">

<img src="../../src/Spacetide/Assets/app.png" width="96" alt="" />

# SpaceTide

### Ổ đĩa của bạn đã đầy. Vài giây là biết ngay lý do.

Ứng dụng nhanh và đẹp cho các ổ đĩa trong máy tính Windows của bạn. Nó cho bạn thấy thứ gì đang chiếm hết chỗ, tìm ra bất kỳ tệp nào trong khoảng một mili giây, dọn sạch rác, còn sao chép, đổi tên hay khôi phục tệp cũng làm được hết.

<a href="https://www.spacetide.app/vi/get"><img src="images/vi/button-free.svg" width="250" alt="Tải miễn phí" /></a>
<a href="https://www.spacetide.app/vi/get"><img src="images/vi/button-full.svg" width="250" alt="Mua bản đầy đủ, $10 trả một lần" /></a>

[Trang web](https://www.spacetide.app/vi/) &nbsp;·&nbsp; [Làm được gì](#tour) &nbsp;·&nbsp; [Nhanh cỡ nào](#speed) &nbsp;·&nbsp; [Miễn phí hay đầy đủ](#free) &nbsp;·&nbsp; [Tự dựng lấy](#build) &nbsp;·&nbsp; [Hướng dẫn sử dụng](../user-guide.md)

<sub>Windows 7 SP1 đến 11, 64-bit &nbsp;·&nbsp; [Giấy phép FSL-1.1-MIT](../../LICENSE.md) &nbsp;·&nbsp; [Ủng hộ qua PayPal](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD)</sub>

</div>

![SpaceTide vẽ một ổ đĩa đầy thành bản đồ, mở thư mục lớn nhất rồi đổi bản đồ sang các biểu đồ khác](../screenshots/tour.webp)

<p align="center"><strong>Không quảng cáo. Không tài khoản. Bản quét ở lại trên máy của bạn.</strong></p>

<a id="speed"></a>

## Nhanh, và có số đo hẳn hoi

<img src="images/vi/speed-small-files.svg" alt="Sao chép 10.000 tệp nhỏ: SpaceTide 0,57 s, Robocopy 1,07 s, FastCopy 1,85 s, TeraCopy 2,79 s, Windows 11,17 s" width="100%" />

<img src="images/vi/speed-large-file.svg" alt="Sao chép một tệp 5 GB: SpaceTide 1,31 s, FastCopy 1,46 s, Robocopy 1,51 s, Windows 2,21 s, TeraCopy 3,43 s" width="100%" />

<img src="images/vi/speed-scan.svg" alt="Quét một ổ đĩa 3,3 TB: SpaceTide 1,41 s, WizTree 6,56 s, WinDirStat 7,29 s, TreeSize Free 23,72 s" width="100%" />

**Tệp nào cũng tìm ra trong khoảng một mili giây.** Cứ mỗi chữ bạn gõ, SpaceTide lướt hết tên của 3 triệu tệp trong 1,7 ms.

**Nhanh nhất ở 10 trên 12 bài thử sao chép** khi so với Windows, Robocopy, TeraCopy và FastCopy. Đổi tên 20.000 tệp cũng chỉ mất 0,43 s.

Đây là thời gian trung vị trên một máy tính: Windows 11, Ryzen 9 9950X3D, SSD Samsung 990 PRO và Crucial T705. Thời gian quét được đo bằng SpaceTide Free 1.4.0. Thời gian sao chép tính đến khi mọi tệp đã nằm trên ổ đĩa. Windows là thao tác sao chép của chính File Explorer, chạy không có cửa sổ, còn Robocopy chạy với thiết lập nhanh nhất trong bốn thiết lập. Ổ đĩa và tệp của bạn sẽ cho thời gian khác.

[Toàn bộ kết quả sao chép, kể cả những bài chúng tôi không thắng](../copy-benchmarks.md) &nbsp;·&nbsp; [Toàn bộ kết quả quét](../benchmarks.md) &nbsp;·&nbsp; [Biểu đồ trên trang web](https://www.spacetide.app/vi/benchmarks)

<a id="uses"></a>

## Bạn sẽ làm gì với nó?

- **Game mới cần 80 GB ngay tối nay.** Mở **Tệp lớn nhất**, những bản ghi hình bị bỏ quên và bộ cài cũ sẽ xếp hàng từ lớn đến nhỏ. **Ứng dụng và trò chơi** cho biết mỗi game thực sự chiếm bao nhiêu, và cho bạn gỡ luôn những game đã phá đảo.
- **“Tháng trước ổ đĩa này còn trống một nửa.”** **Thay đổi** so sánh hai lần quét và chỉ ra thư mục nào đã phình to, to thêm bao nhiêu.
- **400 GB phải chuyển sang SSD mới.** Dán trong File Explorer và SpaceTide tiếp quản: tốc độ tối đa, tạm dừng và tiếp tục được, và mọi tệp đều được đọc lại trước khi bản gốc bị xóa.
- **Bạn cần một tệp giữa hai triệu tệp.** Gõ `*.mp4 size:>1gb` và nó đã hiện ra trước khi bạn gõ xong dòng.
- **4.000 ảnh kỳ nghỉ mang tên IMG_0001.** **Đổi tên** gắn cho chúng ngày tháng, địa điểm và số thứ tự. Bạn thấy trước mọi tên mới, và có thể hoàn tác cả loạt.
- **Ba bản sao lưu của cùng một bộ ảnh.** **Tệp trùng lặp** so sánh nội dung bên trong tệp chứ không chỉ cái tên, và cho biết bạn lấy lại được bao nhiêu chỗ.
- **Bạn lỡ xóa nhầm thư mục.** **Khôi phục** đi tìm nó và cho bạn biết tệp nào vẫn còn nguyên vẹn.
- **SSD này có đang xuống cấp không?** **Tình trạng ổ đĩa** trả lời bằng lời lẽ dễ hiểu và đo tốc độ của nó trong chưa đầy nửa phút.

<a id="tour"></a>

## Tham quan một vòng

### Mười lăm cách nhìn ổ đĩa của bạn

Khối càng lớn thì càng chiếm nhiều chỗ. Trỏ vào, cuộn để vào sâu, nhấp để mở. Xem một biểu đồ hoặc bốn biểu đồ cùng lúc; tất cả đều đi theo thư mục bạn đang mở.

![Bản đồ cây, biểu đồ tia nắng, bong bóng, luồng, biểu đồ tròn 3D và nhũ băng của cùng một ổ đĩa, lần lượt hiện ra](../screenshots/charts.webp)

### Tìm bất kỳ tệp nào trong khoảng một mili giây

Ổ đĩa đã quét rồi thì chỉ cần gõ vài chữ trong tên, ngón tay chưa rời phím mà danh sách đã hiện ra. Thêm kích thước, ngày hoặc loại tệp, rồi gửi những gì tìm được sang Đổi tên, Sao chép / Di chuyển hoặc Xóa.

![Mỗi chữ gõ thêm, kết quả tìm kiếm lại ít đi, và bản đồ sáng lên ở nơi có chúng](../screenshots/search-typing.webp)

### Dọn rác và ngắm chỗ trống quay về

**Dọn dẹp** tìm bộ nhớ đệm, tệp cập nhật cũ và những thứ còn sót lại, nói rõ từng thứ là gì, và chỉ xóa những gì bạn đánh dấu.

![Dọn dẹp xóa lần lượt từng bộ nhớ đệm trong khi dung lượng trống trên ổ đĩa tăng dần](../screenshots/cleaning.webp)

### Đổi tên hàng nghìn tệp cùng lúc

Xếp chồng các quy tắc cho ngày tháng, số thứ tự, thông tin ảnh và thẻ bài hát. Mọi tên mới đều hiện trên màn hình trước khi có gì thay đổi, và sau này bạn vẫn hoàn tác được tất cả.

![Tên do máy ảnh đặt biến thành tên có ngày tháng và số thứ tự trong lúc quy tắc đang được gõ](../screenshots/renaming.webp)

### Sao chép và di chuyển ở tốc độ tối đa

Ngay trong ứng dụng hoặc bằng Ctrl+V trong File Explorer. Xếp hàng bao nhiêu tùy thích, tạm dừng cái nào cũng được, và cho kiểm tra từng bản sao.

![Trang Sao chép / Di chuyển: chuyển những gì, chiếm bao nhiêu chỗ và ổ đĩa bên kia còn lại bao nhiêu](../screenshots/copying.webp)

### Và công cụ cho mọi việc còn lại

<table>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/largest-files.png" alt="Những tệp lớn nhất trên một ổ đĩa, lọc theo video cũ, và vị trí của chúng" width="100%"><br>
    <strong>Tệp lớn nhất.</strong> Những tệp to nhất trên ổ đĩa, theo loại, độ cũ hoặc tên. Nhìn qua một lượt là biết bỏ được thứ gì.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/changes.png" alt="Dung lượng đã dùng trong tám tuần và những thư mục đã phình to" width="100%"><br>
    <strong>Thay đổi.</strong> Xem thư mục nào phình to và phình từ lúc nào. Quét theo lịch sẽ cảnh báo bạn trước khi ổ đĩa đầy.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/duplicates.png" alt="Những tệp có bản sao trên hai ổ đĩa, và vị trí của các bản sao" width="100%"><br>
    <strong>Tệp trùng lặp.</strong> Những tệp bạn có đến hai bản, và cả những thư mục giống nhau. Mỗi thứ luôn được giữ lại một bản.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/apps-and-games.png" alt="Ứng dụng và trò chơi xếp theo dung lượng chiếm dụng, mỗi mục kèm một nút Gỡ cài đặt" width="100%"><br>
    <strong>Ứng dụng và trò chơi.</strong> Kích thước thật của game Steam, Epic và Battle.net và của mọi ứng dụng, kèm nút để gỡ cài đặt.
  </td>
</tr>
<tr>
  <td width="50%" valign="top">
    <img src="../screenshots/recover.png" alt="Các tệp đã xóa tìm thấy trên một ổ đĩa, mỗi tệp kèm tình trạng của nó" width="100%"><br>
    <strong>Khôi phục.</strong> Tệp đã xóa từ Thùng rác, từ chính ổ đĩa và từ các điểm khôi phục của Windows, tệp nào cũng được kiểm tra trước.
  </td>
  <td width="50%" valign="top">
    <img src="../screenshots/drive-health.png" alt="Nhiệt độ, độ hao mòn và tốc độ của ba ổ đĩa, mỗi ổ kèm một kết luận" width="100%"><br>
    <strong>Tình trạng ổ đĩa.</strong> Nhiệt độ, độ hao mòn và tốc độ, chúng nói lên điều gì và bạn nên làm gì.
  </td>
</tr>
</table>

### 28 chủ đề, hoặc tự làm chủ đề riêng

Tối, sáng, rực rỡ hay dịu mắt. Chọn màu biểu đồ, phông chữ, biểu tượng và thanh tiến độ, sắp xếp các trang, và dùng bằng 25 ngôn ngữ.

![Cùng một cửa sổ lần lượt khoác lên mười một chủ đề](../screenshots/themes.webp)

<details>
<summary><strong>Mọi thứ khác trong ứng dụng</strong></summary>

- **Xóa** đưa tệp vào Thùng rác, xóa vĩnh viễn hoặc ghi đè trước khi xóa. Nó không đụng đến bản thân Windows.
- **Thư mục đã ghim** chỉ cách một cú nhấp, hoặc bấm Ctrl+1 đến Ctrl+9.
- **Tác vụ** cho thấy mọi thứ đang chạy hoặc đang chờ. Tạm dừng, dừng hẳn hoặc đổi thứ tự.
- **Bản ghi hành động** lưu mọi lần sao chép, di chuyển, đổi tên và xóa, và hoàn tác những gì có thể hoàn tác. **Lịch sử quét** giữ lại các bản quét của bạn.
- **Nén** game và thư mục để lấy lại chỗ trống mà không phải xóa gì.
- **Quyền hạn** của một tệp hoặc cả thư mục, xuất ra CSV, Excel, HTML hoặc văn bản.
- **Làm mọi thứ bằng bàn phím**: phím chức năng, phím mũi tên để đi lại trong biểu đồ và ba bộ phím tắt. F1 liệt kê tất cả.
- Ổ đĩa **Linux (WSL)**, **exFAT** và **FAT**, cùng các thư mục mạng.
- **Xuất** bản quét, kết quả tìm kiếm và biểu đồ ra CSV và PNG.
- **Màu sắc cho người mù màu**, chủ đề tương phản cao, chữ lớn hơn, và tiếng Ả Rập, tiếng Ba Tư, tiếng Urdu hiển thị từ phải sang trái.
- **Dòng lệnh** dành cho script:

```powershell
SpaceTide.exe --find "*.mp4 size:>1gb" D:\ --top 20 --csv videos.csv
SpaceTide.exe --largest C:\Users --top 20
SpaceTide.exe --drives
```

[Hướng dẫn sử dụng](../user-guide.md) trình bày từng trang kèm ví dụ. Có chỗ dịch nghe không ổn? [Hãy báo cho chúng tôi](https://github.com/zitahdev/SpaceTide/issues).

</details>

<a id="suite"></a>

## Ứng dụng duy nhất mà ổ đĩa của bạn cần đến

| Việc cần làm | Nhiều người cài | SpaceTide có |
| --- | --- | --- |
| Xem thứ gì đang chiếm đầy ổ đĩa | WinDirStat, WizTree hoặc TreeSize | **Duyệt**, mười lăm biểu đồ từ một lần quét |
| Sao chép và di chuyển ở tốc độ tối đa | TeraCopy hoặc FastCopy | **Sao chép / Di chuyển**, dùng được cả bằng Ctrl+V trong File Explorer |
| Tìm mọi tệp ngay khi bạn gõ | Everything | Ô tìm kiếm trong **Duyệt** |
| Đổi tên hàng nghìn tệp | Bulk Rename Utility | **Đổi tên**, có xem trước và hoàn tác |
| Lấy lại tệp đã xóa | Recuva | **Khôi phục** |
| Kiểm tra tình trạng ổ đĩa | CrystalDiskInfo | **Tình trạng ổ đĩa** |

Tất cả gói gọn trong một bản tải 6,4 MB.

<a id="free"></a>

## Bắt đầu miễn phí. Muốn trọn bộ thì trả tiền một lần.

| | SpaceTide Free | SpaceTide |
| --- | :---: | :---: |
| Quét mọi ổ đĩa, đủ mười lăm biểu đồ, đủ 28 chủ đề | ✅ | ✅ |
| Tìm kiếm, Tệp lớn nhất, Tệp trùng lặp, Thay đổi, Tình trạng ổ đĩa | ✅ | ✅ |
| Đổi tên và khôi phục | Tối đa 100 tệp mỗi lần | ✅ Không giới hạn |
| Sao chép và di chuyển | Tối đa 100 tệp, 10 GB mỗi lần | ✅ Không giới hạn |
| Dọn dẹp, nén và xóa tệp trùng lặp | Tối đa 10 GB mỗi lần | ✅ Không giới hạn |
| Xóa, gỡ cài đặt và hoàn tác | ✅ | ✅ |
| Sao chép, di chuyển và dán trong File Explorer | | ✅ |
| Quét theo lịch, xuất dữ liệu, dòng lệnh | | ✅ |
| Giá | $0 | $10 trả một lần, cập nhật miễn phí |

<div align="center">

<a href="https://www.spacetide.app/vi/get"><img src="images/vi/button-free.svg" width="250" alt="Tải miễn phí" /></a>
<a href="https://www.spacetide.app/vi/get"><img src="images/vi/button-full.svg" width="250" alt="Mua bản đầy đủ, $10 trả một lần" /></a>

</div>

Dùng trên bao nhiêu máy tính của riêng bạn cũng được, và được hoàn tiền trong vòng 30 ngày nếu thấy không hợp. Mã nguồn được công khai, nên bạn cũng có thể [tự dựng bản đầy đủ](#build) miễn phí.

## Tệp của bạn được xử lý cẩn thận

- **Bản quét ở lại trên máy của bạn.** Không tài khoản, không quảng cáo. Ứng dụng có hỏi spacetide.app xem đã có phiên bản mới hơn chưa, và bạn có thể tắt việc đó. [Nó gửi gì khi hỏi](https://www.spacetide.app/vi/privacy)
- **Bạn thấy trước khi nó xảy ra.** Mọi thao tác xóa, đổi tên và dọn dẹp đều cho thấy nó sẽ đụng tới những gì, và tệp bị xóa sẽ vào Thùng rác, trừ khi bạn chọn khác. Trang Dọn dẹp xóa vĩnh viễn những mục bạn đồng ý.
- **Bản gốc bị xóa sau cùng.** Khi chuyển sang ổ đĩa khác, mỗi tệp mới đều được đọc lại xong thì tệp cũ mới bị xóa.
- **Đổi ý rồi?** Các lần đổi tên và di chuyển đều hoàn tác được từ bản ghi hành động.
- **Bản tải về có chữ ký.** Zitah LLC ký mọi bản phát hành, và mỗi bản tải về đều hiển thị mã SHA-256 của nó.

## Bạn đang dùng công cụ khác?

<details>
<summary>Những gì SpaceTide bổ sung so với WizTree, WinDirStat, TreeSize, Everything và các công cụ khác</summary>

| Nếu bạn dùng | SpaceTide bổ sung |
| --- | --- |
| [WizTree](https://www.spacetide.app/vi/wiztree-alternative) | So sánh hai lần quét, tìm tệp trùng lặp theo nội dung và xem ổ đĩa qua mười lăm biểu đồ. |
| [WinDirStat](https://www.spacetide.app/vi/windirstat-alternative) | Xem thư mục nào phình to giữa hai lần quét, rồi di chuyển hoặc đổi tên những gì tìm được trong một lượt. |
| [TreeSize](https://www.spacetide.app/vi/treesize-alternative) | Lịch sử quét, tệp trùng lặp, quyền hạn, quét theo lịch và dòng lệnh trong một ứng dụng $10, dùng ở nhà lẫn ở nơi làm việc. |
| [SpaceSniffer](https://www.spacetide.app/vi/spacesniffer-alternative) | Thêm mười bốn biểu đồ ngoài bản đồ cây, một danh sách đã sắp xếp ngay bên cạnh, và những bản quét bạn có thể so sánh về sau. |
| [Everything](https://www.spacetide.app/vi/everything-search-alternative) | Kích thước bên cạnh mỗi kết quả, vị trí của nó trên ổ đĩa, và đổi tên hay di chuyển toàn bộ kết quả cùng lúc, có hoàn tác. |
| [Bulk Rename Utility](https://www.spacetide.app/vi/bulk-rename-utility-alternative) | Các quy tắc theo đúng thứ tự bạn muốn, có xem trước từng bước, đổi tên được cả những tệp tìm thấy trên toàn ổ đĩa, và hoàn tác về sau. |
| [Recuva](https://www.spacetide.app/vi/recuva-alternative) | Mỗi tệp được kiểm tra trước khi được coi là nguyên vẹn, cộng thêm một nơi nữa để tìm: các điểm khôi phục của Windows. |
| [CrystalDiskInfo](https://www.spacetide.app/vi/crystaldiskinfo-alternative) | Kết luận kèm lý do, lời khuyên nên làm gì và bài đo tốc độ, không cần quyền quản trị viên. |
| [CCleaner](https://www.spacetide.app/vi/ccleaner-alternative) | Mọi mục đều được giải thích trước khi xóa, không trình dọn registry, không dịch vụ chạy nền, không thuê bao. |

Những gì chúng tôi nói về các công cụ khác đều lấy từ trang web của chính họ. [Các trang so sánh](https://www.spacetide.app/vi/compare) nêu rõ nguồn và cho biết khi nào mỗi công cụ là lựa chọn tốt hơn. Thấy chỗ sai? [Hãy báo cho chúng tôi](https://github.com/zitahdev/SpaceTide/issues).

</details>

## Yêu cầu hệ thống

Windows 7 SP1 đến Windows 11, x64, với [.NET Framework 4.8](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements). Sao chép bằng SpaceTide trong File Explorer cần Windows 10 (bản dựng 19041 trở lên) hoặc Windows 11. SpaceTide khởi chạy không cần quyền quản trị viên và đề nghị khởi động lại với quyền đó để quét cả ổ đĩa nhanh nhất.

<a id="build"></a>

## Tự dựng lấy

**Cách này dựng bản đầy đủ miễn phí.** Bạn chỉ cần Windows và bộ công cụ dựng của Microsoft.

1. Cài [Visual Studio Community](https://visualstudio.microsoft.com/vs/community/) và chọn **.NET desktop development**.
2. Chọn **Code → Download ZIP** ở phía trên. Giải nén rồi mở **Spacetide.sln**.
3. Chọn **Release** trên thanh công cụ. Chọn **Build → Build Solution** (Ctrl+Shift+B).
4. Mở `src\Spacetide\bin\Release\SpaceTide.exe` trong thư mục đã giải nén.

Các cách dựng khác, cấu trúc dự án và việc đóng gói có trong [README tiếng Anh](../../README.md#build).

## Tìm hiểu thêm

- [Hướng dẫn sử dụng](../user-guide.md): mọi trang của ứng dụng, kèm ví dụ
- [SpaceTide hoạt động thế nào](../how-it-works.md): quét nhanh, nhật ký thay đổi, xác minh bản sao, khôi phục và tình trạng ổ đĩa
- [Kết quả đo hiệu năng](../benchmarks.md) và [kết quả đo sao chép](../copy-benchmarks.md): kết quả và những gì đã dùng
- [Nhật ký phát hành](../../CHANGELOG.md): những gì thay đổi trong từng bản phát hành
- [Đóng góp](../../CONTRIBUTING.md): sơ đồ mã nguồn, dựng, kiểm thử và ảnh chụp màn hình
- [Báo cáo bảo mật và quyền riêng tư](../../SECURITY.md): cách báo cáo riêng một vấn đề

## Ủng hộ SpaceTide

Nếu SpaceTide giúp bạn tiết kiệm thời gian, hãy [ủng hộ qua PayPal số tiền mà bạn thấy xứng đáng](https://www.paypal.com/donate/?business=support%40zitah.dev&item_name=SpaceTide&currency_code=USD). Bạn tự chọn số tiền. [Phản hồi và báo lỗi](https://github.com/zitahdev/SpaceTide/issues) cũng rất có ích.

## Chính sách ký mã

Zitah LLC ký các bản tải về của SpaceTide cho Windows, kể cả SpaceTide Free. [Chính sách phát hành](../RELEASING.md) giải thích ai rà soát mã nguồn, các bản tải về được dựng ra sao và cách kiểm tra chữ ký.

## Giấy phép

Mã nguồn của SpaceTide được công khai theo [Functional Source License (FSL-1.1-MIT)](../../LICENSE.md). Bạn có thể đọc, dựng, sửa đổi và sử dụng nó ở nhà hoặc ở nơi làm việc, nhưng không được bán hay cung cấp nó trong một sản phẩm thương mại cạnh tranh. Mỗi bản phát hành cũng chuyển sang giấy phép MIT sau hai năm kể từ ngày ra mắt. Giấy phép của biểu tượng, xxHash và ChainHash nằm trong [thông báo của bên thứ ba](../../THIRD-PARTY-NOTICES.txt).
