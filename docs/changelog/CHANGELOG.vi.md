# SpaceTide · Có gì mới

<p align="center">
  <a href="../../CHANGELOG.md">English</a> |
  <a href="CHANGELOG.de.md">Deutsch</a> |
  <a href="CHANGELOG.es.md">Español</a> |
  <a href="CHANGELOG.fr.md">Français</a> |
  <a href="CHANGELOG.it.md">Italiano</a> |
  <a href="CHANGELOG.nl.md">Nederlands</a> |
  <a href="CHANGELOG.pl.md">Polski</a> |
  <a href="CHANGELOG.pt.md">Português (Brasil)</a> |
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
  <strong>Tiếng Việt</strong> |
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

### Mới

- **Nhật ký → Thông báo**. 200 thông báo gần nhất được lưu cho đến khi bạn đóng SpaceTide.
- **Dung lượng lưu trữ của bạn theo thời gian.** **Thay đổi trên ổ đĩa** thể hiện những dữ liệu được thêm vào và những dữ liệu bị xóa trong mỗi giờ, ngày, tuần hoặc tháng, bằng màu sắc tương ứng với thư mục chứa chúng. **Các lớp** hiển thị mức độ tăng trưởng hoặc thu hẹp của từng thư mục, và **Đường** chỉ hiển thị dung lượng đã sử dụng. Bên cạnh biểu đồ, các thư mục có nhiều thay đổi nhất sẽ được đánh dấu bằng một đường nhỏ. Bạn có thể phóng to bằng cách sử dụng con lăn chuột, kéo các điểm đánh dấu, và danh sách cũng như bản đồ sẽ hiển thị các tệp liên quan.
- **Quét theo giờ.** Trong mục **Thay đổi trên ổ đĩa**, sử dụng **Tự động quét** để chọn lịch trình và xem thời điểm quét tiếp theo sẽ diễn ra. Đối với các ổ đĩa hỗ trợ, SpaceTide chỉ đọc những dữ liệu đã thay đổi kể từ lần quét cuối cùng.
- **Chọn những gì sẽ được quét theo lịch trình**, trong **Cài đặt → Quét theo lịch trình**: đánh dấu các ổ đĩa, thêm thư mục và nhóm một số thư mục lại với nhau bằng cách đặt tên. Mỗi nhóm sẽ hiển thị thời gian quét tiếp theo. Các lần quét của các ổ đĩa khác nhau sẽ diễn ra đồng thời, và chỉ những lần quét trên cùng một ổ đĩa mới phải chờ lẫn nhau.
- **Biểu tượng cho biết quá trình quét đang diễn ra.** Bên cạnh đồng hồ, một vòng tròn màu xanh lá cây đang xoay, và nút trên thanh tác vụ có một chấm màu xanh lá cây. **Cài đặt → Chung** để tắt tính năng này.
- **Cảnh báo dung lượng đĩa** hiện sẽ hiển thị dưới dạng một thông báo nhỏ cạnh đồng hồ. Thông báo này sẽ xuất hiện khi ổ đĩa sắp đầy, miễn là SpaceTide đang chạy, chứ không chỉ sau khi quét theo lịch trình. Chỉ cần một cú nhấp chuột, bạn sẽ biết được những gì đang chiếm dung lượng ổ đĩa, và tùy chọn **"Không hiển thị lại cho D:"** sẽ tắt các thông báo cho ổ đĩa đó. Chọn giới hạn dung lượng (theo đơn vị GB hoặc phần trăm) và các ổ đĩa cần theo dõi trong mục **Cài đặt → Chung**, hoặc tắt hoàn toàn các thông báo.
- **Cửa sổ nhỏ cho Thùng rác.** Lệnh **Dọn sạch Thùng rác bằng SpaceTide…** trong menu Thùng rác yêu cầu bạn xác nhận và hiển thị tiến trình trong cửa sổ riêng có các nút **Tạm dừng** và **Dừng**. Cửa sổ chính của SpaceTide không còn mở ra khi bạn dùng lệnh này.
- **Biểu tượng bên cạnh đồng hồ sẽ hiển thị** miễn là SpaceTide đang chạy, và cả khi cửa sổ của nó đang mở. Nhấp vào biểu tượng đó để quay lại cửa sổ. **Cài đặt → Chung → Hiển thị biểu tượng trên thanh tác vụ** sẽ ẩn biểu tượng đó đi.
- **Màu sắc cho mọi biểu đồ.** Trong phần **Cài đặt → Biểu đồ**, bạn sẽ thấy tất cả các biểu đồ từ mọi trang được tập hợp ở một nơi, bao gồm cả biểu đồ về thay đổi ổ đĩa, sao chép/di chuyển, đổi tên, khôi phục, dọn dẹp và tình trạng ổ đĩa. Các biểu đồ này sẽ tuân theo chủ đề bạn đã chọn và mỗi biểu đồ có thể có màu sắc riêng. Một hình ảnh sẽ hiển thị chính xác những gì bạn đã thay đổi, và các cài đặt sẵn của bạn sẽ áp dụng cho tất cả các biểu đồ.
- **Trình quản lý tệp**, một giao diện mới để bạn làm việc với các thư mục: mở bao nhiêu thư mục tùy thích và sắp xếp chúng cạnh nhau, mỗi thư mục có các tab riêng, đồng thời sao chép hoặc di chuyển tệp giữa các thư mục bằng một nút bấm, một phím tắt, chuột hoặc menu chuột phải.
- **Cài đặt mặc định cho bảng điều khiển mới.** Trong **Cài đặt → Trình quản lý tệp**, chọn chế độ xem và sắp xếp riêng cho các thư mục và **PC này**. Thiết lập thứ tự và độ rộng của cột, điều hướng thư mục, hiển thị các mục ẩn, thanh hiển thị kích thước và nhiều tùy chọn khác. Chế độ xem trước sẽ tuân theo các lựa chọn của bạn. Các bảng điều khiển đã mở sẽ giữ nguyên các cài đặt của chúng.
- **Tìm kiếm trong Trình quản lý tệp.** Khi bạn nhập liệu, biểu tượng kính lúp trong một bảng điều khiển hoặc phím tắt **Ctrl+F** sẽ tìm kiếm tên trong thư mục, bao gồm tất cả các tệp bên trong, trên toàn bộ ổ đĩa hoặc trên toàn bộ máy tính. Nó có đầy đủ các tính năng như tìm kiếm trong **Sử dụng ổ đĩa**: hướng dẫn, lịch sử tìm kiếm gần đây và bộ lọc theo loại, kích thước và thời điểm thay đổi gần nhất. Bạn có thể sao chép, đổi tên hoặc xóa trực tiếp trong kết quả tìm kiếm. Trong khi đó, ổ đĩa chưa từng được quét sẽ được quét, vì vậy lần tìm kiếm tiếp theo sẽ diễn ra ngay lập tức.
- **Gợi ý quét.** Một ô thông báo ở góc màn hình sẽ đề xuất thực hiện quét khi ổ đĩa chưa được quét trước đó, giúp bạn tìm kiếm nhanh chóng ngay từ đầu. Bạn có thể quét toàn bộ máy tính chỉ bằng một cú nhấp chuột, chọn các ổ đĩa cụ thể hoặc tiếp tục làm việc. Khi bạn đóng ô thông báo này, nó sẽ hỏi bạn có muốn hiển thị lại hay không.
- **Phát hiện các lần quét bị gián đoạn.** Nếu SpaceTide bị đóng trong quá trình quét, chương trình sẽ thông báo điều này khi khởi động lại, liệt kê các ổ đĩa vẫn còn thiếu và đề nghị hoàn tất quá trình quét.
- Sắp xếp các bảng theo ý muốn của bạn. Kéo một bảng sang bên cạnh, phía trên hoặc phía dưới bảng khác và bạn sẽ ngay lập tức thấy cách chúng được sắp xếp như thế nào. Kéo một tab ra để tạo thành một bảng riêng biệt, hoặc chọn một bố cục có sẵn. SpaceTide sẽ ghi nhớ các bảng, các tab và kích thước của chúng.
- Kéo các tệp từ một bảng điều khiển sang bảng điều khiển khác, và SpaceTide sẽ hỏi bạn có muốn sao chép hay di chuyển chúng. Chọn **Ghi nhớ lựa chọn của tôi** để thiết lập vĩnh viễn, và bạn cũng có thể tìm thấy tùy chọn này trong **Cài đặt → Trình quản lý tệp**.
- **Nhấp đúp hoặc nhấp đơn.** Trong mục **Cài đặt → Trình quản lý tệp**, chọn cách các thư mục sẽ mở trong Trình quản lý tệp.
- Chế độ **Xem** hiển thị một thư mục dưới dạng chi tiết, danh sách đơn giản, dạng ô, hình thu nhỏ với hai kích cỡ khác nhau hoặc một bức tường ảnh, đồng thời đặt **Cây thư mục** ở bên cạnh. Nhấn phím **Space** để xem bản xem trước lớn và duyệt qua thư mục bằng các phím mũi tên.
- Trong Trình quản lý tệp, chọn **Tùy chọn** → **Sắp xếp theo** hoặc nhấp chuột phải để sắp xếp theo tên, kích thước, thời điểm thay đổi gần nhất hoặc loại trong bất kỳ chế độ xem nào. Chỉ khi chọn **Chi tiết** thì các tiêu đề cột mới hiển thị.
- **Gắn nhãn** cho các tệp và thư mục bằng màu sắc, thêm ghi chú và chọn biểu tượng cho một thư mục. Các nhãn này sẽ được giữ lại khi bạn đổi tên hoặc di chuyển tệp/thư mục đó.
- **Các tệp ZIP, 7z, RAR và TAR** mở giống như các thư mục. Bạn có thể xem nội dung bên trong, sao chép những gì cần thiết, giải nén tất cả vào một thư mục mới hoặc tạo một tệp ZIP từ những mục bạn đã chọn. Quá trình giải nén sẽ sử dụng tất cả các lõi của máy tính. **Tệp ISO** mở như một ổ đĩa. Các định dạng khác ngoài ZIP yêu cầu Windows 11 hoặc phiên bản Windows 10 đã được cập nhật.
- **Ghim** thư mục của một bảng bằng cách sử dụng nút ở cuối đường dẫn của nó. Các thư mục và ổ đĩa đã ghim của bạn sẽ được hiển thị trên một dòng ngay phía trên các bảng, và bạn chỉ cần một cú nhấp chuột để truy cập. Kéo các mục đã ghim để sắp xếp lại. Các phím tắt sẽ thay đổi theo thứ tự mới.
- Nhấp vào một **biểu tượng** của ổ đĩa đã bị ngắt kết nối hoặc thư mục không còn tồn tại nữa, và SpaceTide sẽ cho bạn biết điều gì đã xảy ra. Trong trình quản lý tệp, thư mục sẽ tự động mở khi bạn kết nối lại ổ đĩa.
- **Kéo thả hoặc dán các tệp, thư mục và ổ đĩa vào bất kỳ trang nào**, và chương trình sẽ thực hiện các thao tác phù hợp: Đổi tên, Sao chép/Di chuyển và Xóa, thêm chúng vào danh sách; Tìm kiếm các bản sao và Khôi phục; Hiển thị các tệp lớn nhất, loại tệp và thay đổi trên ổ đĩa trong thư mục đó; Ứng dụng & trò chơi sẽ tìm ứng dụng mà tệp thuộc về. Khi bạn kéo thả một thư mục vào **Đích** trong thao tác Sao chép/Di chuyển, thư mục đó sẽ trở thành đích đến.
- **Các đường dẫn đã sao chép hoạt động tương tự như các tệp gốc.** Sao chép một đường dẫn trong Trình khám phá tệp, một tin nhắn hoặc một đoạn văn bản, sau đó nhấn **Ctrl+V**: Đường dẫn này sẽ được sử dụng trong phần hiển thị dung lượng ổ đĩa và Trình quản lý tệp, đồng thời các trang khác cũng sẽ sử dụng nó. **Ctrl+Shift+C** sao chép đường dẫn của thư mục đang mở khi không có mục nào được chọn.
- Gõ một lệnh như `cmd` hoặc `code .` vào vị trí đường dẫn, và nó sẽ bắt đầu thực thi trong thư mục đang mở.
- **Kết nối SFTP và FTP** sẽ mở trong trình quản lý tệp. Bạn có thể duyệt các tệp và sao chép chúng theo cả hai hướng. SFTP chấp nhận mật khẩu hoặc tệp khóa. Nếu kết nối bị ngắt, SpaceTide sẽ tự động kết nối lại và tiếp tục quá trình sao chép. Để sử dụng các công cụ khác trên các tệp trên máy chủ, hãy sao chép chúng vào một thư mục cục bộ trước.
- **Chức năng Hoàn tác sẽ thực hiện các bước ngược lại theo thứ tự các thay đổi sau này.** Nếu bạn đã đổi tên hoặc di chuyển lại các tệp giống như trước đây, **Hoàn tác…** sẽ hiển thị các lần thực hiện sau này cần phải hoàn tác trước, và thực hiện hoàn tác chúng theo đúng thứ tự. Nó sẽ kiểm tra mọi thứ trước khi thực hiện và cho biết những thay đổi nào không thể hoàn tác và lý do, chẳng hạn như một tệp đã được sửa đổi hoặc một ổ đĩa không được kết nối. Không có dữ liệu nào bị ghi đè.
- **Lịch sử** trong mục **Sao chép / Di chuyển** và **Xóa** cho phép bạn quay lại một công việc trong cùng một cửa sổ. Thu nhỏ một công việc đang chạy để bắt đầu một danh sách khác, sau đó mở lại nó từ **Lịch sử**. **Bản ghi hành động** cũng ghi lại các công việc được bắt đầu ở nơi khác.
- **Lịch sử hoàn tác** trong **Cài đặt → Lịch sử và dữ liệu** sẽ lưu giữ bao nhiêu tùy thích: mọi lần chạy, số lần chạy bạn chọn hoặc dung lượng phù hợp với không gian bạn cung cấp.
- **So sánh** sẽ chỉ ra những điểm khác biệt giữa hai thư mục. **So sánh cả hai thư mục…** sẽ liệt kê tất cả các tệp của cả hai thư mục cạnh nhau, bao gồm tất cả các thư mục con bên trong, trong một cửa sổ riêng.
- **Nhật ký lỗi**, cùng với **Bản ghi hành động** và **Lịch sử quét**: những gì không hoạt động, bao gồm các tệp và lý do. Bạn có thể tìm kiếm và lưu nó dưới dạng tệp CSV.
- **Hiển thị đường dẫn khi di chuột:** khi bạn di chuột qua các tệp và thư mục, chúng sẽ hiển thị toàn bộ đường dẫn của mình. Trong phần **Cài đặt → Kích thước và ngày tháng**, bạn có thể chọn hiển thị đường dẫn từ thư mục đang mở thay vì từ vị trí hiện tại.
- Chỉ cần kéo thả hình ảnh từ trình duyệt và tệp đính kèm từ email vào một thư mục.
- **Xem thử** trong trình quản lý tệp hiển thị tệp đã chọn, kích thước, ngày và các thuộc tính của tệp đó. Bạn có thể phát nhạc và video hoặc chọn một thư mục để xem bản đồ nội dung của thư mục đó. **Cột thư mục** hiển thị đường dẫn phía trên danh sách tệp. Chọn một thư mục để mở cột tiếp theo hoặc chọn một tệp để hiển thị tệp đó bên dưới.
- **Bố cục → Lưu thiết lập sẵn…** trong trình quản lý tệp sẽ lưu các bảng điều khiển cùng với các thư mục và tab của chúng dưới một tên nhất định, và chỉ cần một cú nhấp chuột là có thể mở lại chúng. **Ctrl+Shift+T** sẽ khôi phục các tab và bảng điều khiển mà bạn đã đóng.
- **Tùy chọn** trong mỗi khung cho phép bạn tô màu tên tệp theo loại, đếm kích thước thư mục, mở một cửa sổ mới, in danh sách hoặc xuất nó sang định dạng CSV. **Xuất tất cả…** sẽ xuất tất cả các khung cùng lúc. Mỗi danh sách tuân theo kết quả tìm kiếm, thứ tự sắp xếp và các cột hiển thị của khung tương ứng.
- **Cấp thư mục** trong phần thống kê dung lượng ổ đĩa và trong mọi cây thư mục: các đường kẻ mỏng cho biết mỗi mục thuộc về thư mục nào. Các đường kẻ, sắc thái hoặc tên có màu cũng thực hiện chức năng tương tự; bạn có thể chọn cách hiển thị nào dễ đọc nhất trong **Cài đặt → Sử dụng ổ đĩa**.
- Thanh hiển thị bên dưới mục **Sử dụng ổ đĩa** cho biết loại tệp nào chiếm dung lượng trong thư mục đã chọn, và các thanh biểu thị kích thước bắt đầu từ vị trí tên của mỗi thư mục.
- **Sử dụng ổ đĩa** phân loại kết quả tìm kiếm theo loại tệp và tỷ lệ của vị trí. Phần dưới cùng hiển thị kết quả khớp lớn nhất và, riêng đối với các tệp, kích thước trung bình.
- **Mở trong trang Trình quản lý tệp** và **Hiện trong Sử dụng ổ đĩa** đều nằm trong menu chuột phải, vì vậy bạn có thể thực hiện các thao tác trên một tệp hoặc thư mục trên trang khác. Trong cùng một menu, mục **Công cụ** cho phép bạn thực hiện các thao tác như Đổi tên, Tìm bản sao, Sao chép/Di chuyển, Xóa và Khôi phục (có thể áp dụng cho một hoặc nhiều tệp/thư mục).
- **Sao chép, di chuyển và dán trong Trình quản lý tệp** hoạt động trên nền tảng riêng của SpaceTide, tương tự như trong chức năng Sao chép/Di chuyển.
- **Mới** trong Trình quản lý tệp cho phép bạn tạo một thư mục, một tệp văn bản hoặc bất kỳ loại tệp nào mà các chương trình của bạn hỗ trợ trên Windows, chẳng hạn như tài liệu Word.
- **Dán** ảnh chụp màn hình bằng tổ hợp phím **Ctrl+V**, và trình quản lý tệp sẽ tạo một bản sao của ảnh đó. Lệnh **Dán** có trong menu chuột phải, và nội dung bạn vừa dán sẽ được chọn.
- **Xóa** sẽ hỏi bạn một lần, ngay tại vị trí hiện tại: **Thùng rác** hay **Xóa vĩnh viễn**. Trong mục **Phương pháp**, bạn có thể chọn tùy chọn ghi đè lên các tệp trước khi xóa.
- Trong trình quản lý tệp, khung hiển thị sẽ cho biết bảng điều khiển nào đang hoạt động. Nếu có ba bảng điều khiển trở lên, hãy chọn các ô bên cạnh tab của chúng hoặc **nhấn giữ Ctrl và nhấp** vào tiêu đề của chúng để chọn bảng điều khiển cho các thao tác **Đổi bên**, **Cùng thư mục** và **So sánh**.
- Mỗi tab sẽ lưu lại chế độ xem **PC này** riêng của nó. Bạn có thể chỉ tìm kiếm trong thư mục hiện tại, lọc theo một hoặc nhiều màu nhãn, hoặc nhấp chuột phải vào một tệp để tạo phím tắt Windows.
- **Chỉ một màu duy nhất.** Chọn một màu trong chú giải của biểu đồ hoặc bản đồ, và chỉ những tệp có màu đó mới được giữ nguyên. Nhấp vào để giữ nguyên trạng thái đó, và nhấp lại để xem tất cả các tệp.
- Sắp xếp các trang theo ý muốn của bạn: kéo tên của chúng lên phía trên hoặc nhấp chuột phải vào một trang.
- **Xem → Khôi phục tất cả bố cục…** sẽ khôi phục lại thứ tự, kích thước và trạng thái hiển thị của các phần trong ứng dụng. Các tab và thư mục đang mở vẫn giữ nguyên vị trí.
- **Cài đặt** hiện có bốn nhóm và hai trang mới. Trang **Bàn phím** đánh dấu các phím thường dùng trên hình bàn phím. Trang **File Explorer** tập hợp mọi tính năng của SpaceTide tích hợp với File Explorer.
- Trong mục **Giới thiệu**, **Có gì mới** sẽ mở ra phần ghi chú về bản cập nhật bằng ngôn ngữ bạn đã chọn cho ứng dụng. **Chia sẻ với bạn bè** sẽ sao chép một tin nhắn ngắn kèm theo liên kết đến SpaceTide. Bạn cũng có thể để lại một khoản tiền ủng hộ.
- Trong quá trình cài đặt, bạn có thể thêm **SpaceTide…** vào menu chuột phải của File Explorer. Ban đầu, ô này sẽ không được chọn.
- **Thêm 12 ngôn ngữ nữa**, tổng cộng là 37: tiếng Bulgaria, tiếng Trung (phồn thể), tiếng Croatia, tiếng Đan Mạch, tiếng Phần Lan, tiếng Hy Lạp, tiếng Do Thái, tiếng Hungary, tiếng Na Uy, tiếng Romania, tiếng Serbia và tiếng Slovak. Tiếng Anh ở Anh và Canada, tiếng Pháp ở Canada và tiếng Bồ Đào Nha ở Bồ Đào Nha có những từ ngữ riêng, và người dân ở đó sử dụng chúng theo cách khác nhau. SpaceTide bắt đầu bằng ngôn ngữ bạn đã chọn trên Windows, và tất cả các ngôn ngữ này đều có trong **Cài đặt → Chung**.
- **Linux (WSL)** có một nhóm riêng trong trình chọn vị trí. Bạn có thể quét các bản phân phối đang chạy và các phân vùng đã được gắn kết, tìm các bản sao trùng lặp và sao chép tệp ra ngoài. Trình quản lý tệp liệt kê riêng các vị trí trong những bản phân phối Linux đang chạy. Khi quét **PC này**, SpaceTide chỉ quét các ổ đĩa Windows.
- Trong **Tổng quan**, hãy khởi động bản phân phối Linux khi cần. SpaceTide duy trì bản phân phối đó sau khi quét. Khi bạn thoát, ứng dụng sẽ hỏi trước khi dừng bản phân phối do chính ứng dụng khởi động. Bạn cũng có thể bỏ gắn kết một phân vùng đã xác minh trong /mnt/wsl/ mà không cần ngắt kết nối ổ đĩa.
- **Các tệp trùng lặp trong Google Drive** sẽ được tìm thấy mà không cần tải xuống các tệp đó. SpaceTide so sánh các giá trị kiểm tra (checksum) mà Google Drive trên máy tính của bạn đã có, và không yêu cầu mật khẩu. Bạn có thể tìm kiếm chúng cùng với các ổ đĩa khác của mình.
- **Các bản sao trùng lặp trong OneDrive, Dropbox và Box:** các tệp trên máy tính của bạn sẽ được so sánh giống như các tệp khác. Các tệp chỉ có trên đám mây sẽ không bao giờ được tải xuống, và SpaceTide cho biết có bao nhiêu tệp không được xử lý. Ứng dụng này cũng thông báo cho bạn biết khi nào các bản sao bạn xóa cũng sẽ bị xóa khỏi đám mây.
- **Danh sách dọn dẹp** trong Dọn dẹp: bật winapp2.ini, đây là danh sách các tệp còn sót lại của hơn 2.000 chương trình, và SpaceTide sẽ hiển thị những gì nó tìm thấy trên máy tính của bạn. winapp3.ini dành cho người dùng có kinh nghiệm, kèm theo cảnh báo. Không có mục nào được đánh dấu đặc biệt cho bạn, **Hiện quy tắc** sẽ cho biết mỗi mục đến từ đâu, và danh sách sẽ được cập nhật mà không cần phiên bản mới của SpaceTide. Cảm ơn rất nhiều đến [Winapp2](https://github.com/MoscaDotTo/Winapp2).
- Các danh sách tương tự có thể xóa các **mục registry**, chẳng hạn như các tệp đã mở gần đây. Đó là một tùy chọn riêng. SpaceTide sẽ sao lưu trước, và khi mở lại tệp, mọi thứ sẽ được khôi phục như cũ.
- **Kiểm tra tốc độ toàn diện** trong mục **Tình trạng ổ đĩa**. Chọn nội dung cần kiểm tra, kích thước tệp và tần suất thực hiện mỗi lần kiểm tra. Có các khối dữ liệu lớn và nhỏ, kiểm tra từng khối một hoặc nhiều khối cùng lúc, đọc và ghi đồng thời, và sử dụng 16 luồng cho ổ SSD NVMe. Xem kết quả theo đơn vị MB/s, GB/s, số lượng khối mỗi giây hoặc thời gian phản hồi. SpaceTide sẽ cho biết liệu các kết quả này có bình thường đối với loại ổ đĩa đó hay không và đánh dấu những kết quả thấp hơn mức bình thường.
- **Mỗi kết quả kiểm tra tốc độ đều được lưu lại.** Một biểu đồ hiển thị tất cả các lần kiểm tra của ổ cứng, giúp bạn dễ dàng nhận thấy nếu tốc độ giảm. Nhấp vào một lần kiểm tra để xem chi tiết, và chọn **Sao chép kết quả** để đưa thông tin đó vào một tin nhắn.
- **Trên toàn bộ ổ**, hệ thống sẽ đọc dữ liệu từ đầu đến cuối ổ cứng và hiển thị tốc độ đọc tại mọi vị trí. Những khu vực gặp khó khăn trong quá trình đọc sẽ được đánh dấu.
- **Windows đã phát hiện điều gì trên một ổ đĩa.** **Tình trạng ổ đĩa** cho biết thời điểm Windows lần cuối kiểm tra ổ đĩa để tìm lỗi (chkdsk), kết quả của quá trình đó là gì, thời điểm lần cuối nó sửa chữa sự cố và hiển thị toàn bộ báo cáo. SpaceTide phải được chạy với quyền quản trị viên.
- **Khi nào ổ đĩa sẽ đầy?** Tính năng **Thay đổi trên ổ đĩa** hiển thị xu hướng sử dụng dung lượng và dự đoán thời điểm ổ đĩa có thể đầy, dựa trên tốc độ sử dụng trong những tuần gần đây.
- **Chọn toàn bộ một phần** trong chức năng Dọn dẹp bằng cách nhấp vào ô bên cạnh tên của nó hoặc nhấp chuột phải, sau đó nhập tên của phần đó vào ô **Lọc theo tên** để chỉ hiển thị phần đó.

### Thay đổi

- **Tính năng Khám phá giờ đây được gọi là Sử dụng ổ đĩa**, vì đó chính là chức năng của nó: hiển thị những gì đang chiếm dung lượng ổ cứng của bạn. Các biểu đồ, danh sách, chức năng tìm kiếm, bộ lọc và mục đánh dấu đều vẫn còn nguyên. Ở trên cùng, **Tổng quan**, **Sử dụng ổ đĩa** và **Trình quản lý tệp** được hiển thị trước, sau đó là các chế độ xem khác của kết quả quét và cuối cùng là các công cụ.
- Ban đầu, mục Sử dụng ổ đĩa hiển thị năm cột. Khi bạn mở rộng danh sách, các cột bổ sung không còn tự hiện ra nữa.
- Đặt màu thư mục theo dung lượng đã dùng hoặc số lượng tập tin. Bạn cũng có thể chọn màu riêng cho từng loại tập tin hoặc dùng một màu cho tất cả thư mục.
- Menu chuột phải trong phần **Sử dụng ổ đĩa** hiện tại đã được rút gọn. Lựa chọn **Mở trong trang Trình quản lý tệp** nằm ở trên cùng, và những tùy chọn trước đây không còn hiển thị nữa.
- **SpaceTide hiện đã là phần mềm mã nguồn mở**, theo giấy phép GNU General Public License (GPL-3.0). Bạn có thể sử dụng, xem, biên dịch, sửa đổi và chia sẻ nó. Bất kỳ ai phân phối lại phần mềm này đều phải cung cấp mã nguồn của nó theo cùng một giấy phép. Các phiên bản trước đây vẫn giữ nguyên giấy phép ban đầu.
- Các tệp bạn dán hoặc kéo vào mục **Sử dụng ổ đĩa** và **Trình quản lý tệp** giờ đây sẽ được SpaceTide tự động sao chép và hiển thị trong mục **Tác vụ**, nơi bạn có thể tạm dừng, dừng và kiểm tra chúng. Đối với cửa sổ sao chép của File Explorer như trước đây, hãy bật tùy chọn **Dùng cửa sổ này cả trong SpaceTide** trong mục **Cài đặt → File Explorer**.
- Khi bạn kéo và thả các tệp bằng nút chuột phải trong phần **Sử dụng ổ đĩa** hoặc **Trình quản lý tệp**, hệ thống sẽ hỏi bạn có muốn sao chép hay di chuyển các tệp đó hay không.
- **Xem → Sắp xếp bố cục** hoạt động dựa trên vị trí con trỏ chuột: di chuyển xuống sẽ đặt một phần ở dưới cùng, di chuyển lên sẽ đặt ở trên cùng, và khi di chuột đến một phần khác, hai phần đó sẽ đổi vị trí. Cách này cũng hoạt động ngay cả khi con trỏ chuột vượt ra ngoài lề trang.
- Lệnh **Thêm tập tin hay thư mục…** trong các công cụ Đổi tên, Sao chép / Di chuyển và Xóa mở thẳng cửa sổ chọn tệp. Bạn có thể dùng đường dẫn phía trên danh sách để chuyển thư mục mà vẫn giữ nguyên các mục đã đánh dấu.
- **Thay đổi trên ổ đĩa**, trước đây được gọi là Changes, giờ đây hiển thị tên của các tệp. Nó liệt kê tất cả những gì mới xuất hiện, tăng kích thước, giảm kích thước hoặc bị xóa giữa hai lần quét, kể cả các tệp nhỏ nhất, cùng với thời điểm chúng được tìm thấy. Lần quét đầu tiên bằng phiên bản này sẽ bắt đầu tạo danh sách các tệp. Trước đó, chỉ có các thư mục có dung lượng 1 MB trở lên mới được hiển thị. **Dữ liệu ghi gần đây** cũng hiển thị tên của các tệp.
- **Các lần quét theo lịch sẽ ghi lại tất cả các thay đổi của bạn theo thời gian**, và đó là nội dung chính mà trang của ứng dụng trong phần **Cài đặt** hiển thị. Trang này cho thấy bản ghi đó trông như thế nào, một nút sẽ mở phần **Thay đổi trên ổ đĩa**, và những gì ứng dụng cần để tự động chạy cũng được hiển thị ở đó: biểu tượng trên thanh tác vụ và tùy chọn khởi động cùng Windows. Sau lần quét đầu tiên của một ổ đĩa, **Thay đổi trên ổ đĩa** sẽ đề xuất thiết lập các tùy chọn này.
- **Quét toàn bộ chỉ một thư mục.** Mũi tên bên cạnh **Cập nhật** sẽ quét lại toàn bộ nội dung trong thư mục đang mở, hoặc toàn bộ ổ đĩa nếu bạn muốn. Quá trình này mất nhiều thời gian hơn so với chức năng Cập nhật, vì Cập nhật chỉ quét những thay đổi, và thông tin này cũng được hiển thị trong menu. **Ctrl+F5** thực hiện thao tác này cho thư mục đang mở. Trong **Trình quản lý tệp**, mỗi bảng điều khiển có mũi tên riêng. Lệnh tương tự không còn xuất hiện trong menu của các trang nữa.
- **Dọn Thùng rác…** sẽ nhanh hơn nhiều trên các ổ đĩa NTFS và hiển thị tiến trình, cùng với các tùy chọn **Tạm dừng** và **Dừng**. Sau khi bạn di chuyển một tệp vào thùng rác bằng thao tác **Xóa**, tùy chọn **Dọn Thùng rác…** sẽ nằm ngay cạnh **Hoàn tác**, giúp bạn giải phóng không gian mà không cần mở công cụ dọn dẹp.
- **Bản ghi hành động** lưu lại mọi thay đổi mà SpaceTide thực hiện trên các ổ đĩa của bạn, bao gồm cả các thư mục mới, tệp nén và ứng dụng đã gỡ cài đặt. Việc xóa Thùng rác cho biết có bao nhiêu mục đã bị xóa và chiếm bao nhiêu dung lượng. Một lần chạy mà bạn đã dừng hoặc để lại một số tệp sẽ hiển thị những gì đã được thực hiện và những gì chưa được thực hiện.
- **Lịch sử quét** và thời gian quét cho biết ổ đĩa nào đã được quét bằng chế độ **Quét nhanh** và ổ đĩa nào được quét bằng chế độ **Quét tiêu chuẩn**, cũng như lý do tại sao.
- **Danh sách các thư mục trong phần “Dung lượng ổ đĩa” có màu sắc tương ứng với biểu đồ bên cạnh**, giúp bạn dễ dàng nhận biết thư mục nào tương ứng với phần nào của biểu đồ.
- Một ổ đĩa gần như đầy sẽ hiển thị màu vàng ở mọi nơi, bao gồm cả trong phần **Tổng quan**, phần **Sử dụng ổ đĩa** và trong các danh sách, chứ không chỉ ở một vài chỗ.
- **Tình trạng ổ đĩa** hiển thị nhiệt độ, mức hao mòn và các chỉ số khác trên thang đo, giúp bạn biết được trạng thái hiện tại của ổ đĩa và mức độ gần đến giới hạn cho phép. Danh sách SMART hiển thị giới hạn của từng giá trị và cho biết thời điểm giá trị đó bắt đầu tăng lên. **Nên làm gì** sẽ cho biết khi nào một ổ đĩa chậm sắp đầy.
- **Trình quản lý tệp** hiển thị dung lượng của mỗi tệp và thư mục bằng một thanh màu phía sau mỗi dòng. **Tùy chọn → Thanh kích thước** sẽ tắt tính năng này.
- Bảng điều khiển **Trình quản lý tệp** đang hoạt động sẽ có đường viền mỏng. Sử dụng trình đơn **Tùy chọn** của nó để thay đổi cách hiển thị, số lượng cột và cách điều hướng thư mục mà không ảnh hưởng đến các bảng điều khiển khác.
- **Sao chép / Di chuyển** sẽ hiển thị lượng dữ liệu không thể sao chép hoặc di chuyển do dung lượng đích quá nhỏ, và **Xem nội dung của ổ C:** sẽ mở ổ đĩa đó trong phần **Sử dụng ổ đĩa**.
- Chọn một tập hợp trong mục **Tệp trùng lặp**, và bản đồ sẽ hiển thị tất cả các bản sao của tập hợp đó cùng một lúc. Nếu một số bản sao nằm trong một thư mục mà bản đồ không hiển thị, nó sẽ cho biết vị trí của chúng.
- Tệp trang và tệp chế độ ngủ đông không còn hiển thị trong phần **Thay đổi trên ổ đĩa** nữa. Chỉ cần chọn một ô, chúng sẽ xuất hiện trở lại và luôn có trong danh sách.
- **Dọn dẹp** sẽ di chuyển các mục không cần dọn dẹp đến cuối danh sách, vào mục **Đã sạch**, và hiển thị dung lượng trống hiện tại của ổ đĩa cũng như dung lượng còn lại sau khi dọn dẹp.
- Phần **Đổi tên** ở trên cùng hiển thị số lượng tên đã thay đổi, số lượng tên giữ nguyên và lý do.
- Các biểu đồ nhỏ bên cạnh danh sách hiển thị màu sắc tương ứng với loại tệp, giúp người dùng dễ dàng hơn trong việc đọc và phân biệt.
- Di chuột đến một hàng trong mục **Xóa**, **Kiểu tệp** hoặc **Dọn dẹp**, và bản đồ sẽ hiển thị vị trí của nó, tương tự như các danh sách khác.
- **Tổng quan** giờ đây có các nút chức năng thay vì chỉ có một dòng gạch ngang: **Đo ngay** để xem Dọn dẹp có thể giải phóng bao nhiêu dung lượng, **Tìm ngay** để tìm các tệp trùng lặp và **Lịch quét…** để xem những gì đã thay đổi trong 30 ngày qua.
- **Tệp trùng lặp** hiển thị số lượng bản sao của một tập hợp và loại tệp đó là gì, thay vì chỉ hiển thị tên của một trong số chúng. Các bản sao bên dưới sẽ hiển thị đường dẫn đầy đủ của chúng, giống như trước đây.
- **Tệp trùng lặp** và **Khôi phục** giúp lưu giữ kết quả và các thao tác trên tệp cùng nhau. Bạn có thể quét lại các vị trí đã chọn. Trước khi chuyển sang vị trí khác, SpaceTide sẽ hỏi bạn có muốn xóa kết quả và các dấu đánh dấu hay không. Chọn **Hủy** để giữ lại chúng.
- Trong **Khôi phục**, sau khi chọn **Tạm dừng**, bạn có thể tiếp tục cùng lần quét đó. Nút **Dừng** kết thúc lần quét và giữ lại kết quả đã tìm thấy. Bạn có thể thu gọn mục **Ổ đĩa đã tìm** trong khi quét.
- Dòng chữ hiển thị bên dưới mục **Tệp lớn nhất** và **Kiểu tệp** cho biết nội dung đang được liệt kê khi không có mục nào được chọn.
- Dòng chữ ở cuối cửa sổ ngắn hơn. **Nhật ký** sẽ mở nhật ký bạn đã sử dụng lần cuối và thống kê số lượng lỗi mới, đồng thời biểu tượng hình khiên biểu thị quyền quản trị viên.
- Bản đồ trong mục **Thay đổi trên ổ đĩa** chỉ hiển thị những thay đổi đã xảy ra. Ô vuông càng lớn thì mức độ thay đổi càng lớn. Nhấp vào một ô để tìm thông tin tương ứng trong danh sách.
- **Các tệp lớn nhất** và **Kiểu tệp** giờ đây có thể được tìm kiếm đầy đủ, tương tự như trong mục **Sử dụng ổ đĩa**: theo tên, kích thước, loại, thời điểm thay đổi gần nhất và nhiều hơn nữa, cùng với hướng dẫn và các tìm kiếm gần đây của bạn. Gõ `size:>1gb` hoặc nhấp vào **Lớn hơn 1 GB** trong mục **Bộ lọc** để chỉ xem các tệp có dung lượng lớn hơn 1 GB.
- **Hướng dẫn** sẽ mở ra bên cạnh ô tìm kiếm. Nhấp vào ô tìm kiếm để quay lại các tìm kiếm và gợi ý gần đây, ngay cả khi bạn đã nhập một truy vấn. **Hướng dẫn đổi tên** sẽ mở ra bên cạnh các quy tắc.
- Nhãn **Tìm thấy** và biểu tượng kính lúp đánh dấu kết quả tìm kiếm. Nhãn **Đang lọc** và biểu tượng phễu cho biết bạn đã thu hẹp danh sách hiện có. Thời gian tìm kiếm nằm ở góc dưới bên phải, còn số lượng và kích thước nằm bên trái.
- Xóa nội dung trong ô tìm kiếm để xem các tìm kiếm gần đây và các phím tắt cho các loại, kích thước và ngày tháng của tệp. Để ẩn các gợi ý này, hãy đóng chúng và chọn **Không hiện lại** hoặc tắt **Gợi ý tìm kiếm** trong **Cài đặt → Bố cục**.
- **Tệp trùng lặp** sẽ hiển thị kết quả nhanh hơn nhiều. Trên ổ cứng, tất cả các tập hợp tệp lớn sẽ được liệt kê sau vài giây thay vì vài phút, và SpaceTide tiếp tục so sánh chúng đầy đủ trong khi bạn xem. Khi tắt tùy chọn **Tệp nhỏ nhất → So sánh toàn bộ nội dung**, quá trình tìm kiếm sẽ dừng lại tại đó. Một bản sao vẫn sẽ được so sánh đầy đủ trước khi bị xóa.
- Khi **Tệp trùng lặp** quét toàn bộ ổ đĩa, cửa sổ vẫn phản hồi nhanh dù tìm thấy bao nhiêu bản sao. Vị trí của bạn trong danh sách không thay đổi khi có thêm kết quả.
- Trong mục Tệp trùng lặp, chọn **Mọi kích thước** trong menu **Tập tin nhỏ nhất** để tìm cả những tệp nhỏ nhất.
- Lần tìm kiếm trùng lặp tiếp theo sẽ bỏ qua các tệp không có thay đổi, và bây giờ áp dụng cho tất cả các ổ đĩa NTFS.
- Việc xóa hoàn toàn một thư mục sẽ nhanh hơn nếu tất cả các tệp bên trong đều nằm trong một thư mục duy nhất, chẳng hạn như một dự án chưa được giải nén. Mỗi tệp vẫn sẽ được kiểm tra trước khi bị xóa.
- **Khôi phục** tìm kiếm các tệp nhạc và tệp GZIP trong không gian trống của ổ đĩa nhanh hơn. Trước đây, chương trình sẽ đọc từng tệp hai lần: một lần để xác định điểm cuối của tệp và một lần nữa để kiểm tra.
- Quá trình tìm kiếm các tệp trùng lặp khi bạn đăng nhập với quyền quản trị viên giờ đây cũng nhanh như khi bạn không đăng nhập. Đối với nhiều tệp, hệ thống trước đây sử dụng một phương pháp đọc dữ liệu chậm hơn trên hầu hết các máy tính.
- **SpaceTide khởi động nhanh hơn** và yêu cầu ít bộ nhớ hơn. Cửa sổ và kết quả quét gần đây nhất sẽ hiển thị nhanh chóng hơn, ngay cả khi bạn mở một thư mục bằng nó từ Trình khám phá tệp.
- Trang **Sao chép / Di chuyển** phản hồi nhanh hơn trên các máy tính không có card đồ họa và khi sử dụng Remote Desktop.
- **Các bản quét đã lưu và lịch sử thao tác hoàn tác** chiếm ít dung lượng hơn trên máy tính của bạn và mở nhanh như trước.
- **Quá trình quét lớn** sẽ ít gây tải cho máy tính của bạn hơn. Khi bạn xóa, đổi tên hoặc di chuyển nhiều mục liên tiếp, SpaceTide sẽ chỉ lưu kết quả quét một lần khi bạn tạm dừng thay vì sau mỗi thao tác. Do đó, các danh sách dài với nhiều tệp được chọn sẽ phản hồi nhanh hơn và cần ít bộ nhớ hơn.
- Khi tìm kiếm trong mục **Thêm tập tin hay thư mục…** và trong các cửa sổ chọn ổ đĩa và thư mục, hệ thống sẽ sử dụng cả dữ liệu quét đã lưu của bạn, giúp kết quả hiển thị ngay lập tức thay vì phải quét toàn bộ ổ đĩa như trước đây với SpaceTide.
- **Khi đổi tên toàn bộ ổ đĩa**, hệ thống sẽ tính toán một lần dựa trên lần quét gần nhất, ngay cả khi có hàng triệu tệp. Trước đây, SpaceTide sẽ đọc lại từng thư mục trên ổ đĩa và bắt đầu lại mỗi khi bạn chọn hoặc bỏ chọn một ổ đĩa khác. **Thêm** chỉ đọc những thay đổi kể từ lần quét trước.
- Nếu một tệp có nhiều tên (liên kết cứng), bạn có thể tìm tệp đó bằng bất kỳ tên nào. Kích thước vẫn chỉ được tính một lần và các tên còn lại có nhãn **Dùng chung**.
- Các thông báo trước đây bị cắt ngắn hoặc chứa thuật ngữ kỹ thuật giờ đây được trình bày dưới dạng câu hoàn chỉnh, sử dụng ngôn ngữ thông thường, chẳng hạn như: “Đã thực hiện quét toàn bộ vì dung lượng đã sử dụng của ổ đĩa thay đổi nhiều hơn dự kiến.” Trong mỗi danh sách, lý do tại sao một tệp hoặc thư mục không thể sao chép, di chuyển, xóa hoặc khôi phục sẽ được hiển thị ngay bên dưới tên của nó.
- Khi có phiên bản mới, thẻ thông báo sẽ tự động mở ra trong khi bạn đang sử dụng SpaceTide. Cho đến nay, chỉ có nút **Cập nhật** hiển thị.
- **SpaceTide Free** đã bỏ giới hạn 100 tệp và 10 GB khi sao chép, di chuyển, dọn dẹp và nén. Tính năng quét theo lịch và lịch sử thay đổi trên ổ đĩa cũng miễn phí. Bạn có thể đổi tên từng mục, khôi phục các mục trong Thùng rác, tìm tệp trùng lặp và xem trước các tệp có thể khôi phục.
- **Phiên bản trả phí** cho phép đổi tên hàng loạt, lưu các tệp khôi phục được sau khi xóa vĩnh viễn và xóa các bản sao thừa trong từng nhóm tệp trùng lặp hoặc thay thế chúng bằng liên kết cứng. Phiên bản này còn hỗ trợ dán tệp qua SpaceTide trong File Explorer, thêm lệnh vào menu Thùng rác, cảnh báo sắp hết dung lượng, xuất dữ liệu và sử dụng dòng lệnh.
- Khi bạn nâng cấp từ **SpaceTide Free**, trình cài đặt sẽ chờ bạn chọn có để SpaceTide xử lý thao tác dán tệp trong File Explorer hay không.

### Đã sửa lỗi

- Việc sao chép sang một ổ đĩa mà bạn có thể tháo ra chỉ hoàn tất khi tất cả các tệp đã được sao chép vào đó. Các tệp nhỏ trên ổ USB và các bản sao vào ổ đĩa ngoài qua Thunderbolt, eSATA hoặc FireWire vẫn có thể đang được sao chép khi SpaceTide thông báo rằng quá trình đã hoàn tất. **Chờ đến khi mỗi bản sao nằm trên ổ đĩa** trong **Cài đặt → Sao chép / Di chuyển** giờ đây cũng sẽ chờ các tệp nhỏ.
- Trước đây, tác vụ sao chép đã hoàn tất có thể hiển thị như một tác vụ mới chưa bắt đầu. **Lịch sử** nay phân biệt tác vụ đã hoàn tất với danh sách trống tiếp theo.
- **Bản ghi hành động** từng hiển thị nút **Hoàn tác** ngay cả khi đã xác nhận mục đó không còn trong Thùng rác. Giờ đây, nút sẽ ẩn đi khi không thể hoàn tác.
- Trước đây, khi đổi ổ đĩa trong **Khôi phục**, kết quả của ổ đĩa cũ có thể vẫn hiện trên màn hình và bạn không dùng được **Tìm trong vùng trống**. Giờ đây, khi chọn cả ổ đĩa trong thẻ **Đã xoá vĩnh viễn**, tùy chọn này sẽ áp dụng cho ổ đĩa đang chọn.
- Giao diện Thùng rác không còn hiển thị các điều khiển để quét các tệp đã xóa vĩnh viễn.
- Trước đây, nếu truy vấn chỉ có một toán tử như `video:`, ứng dụng có thể hiển thị truy vấn đó như một bộ lọc và ẩn thời gian tìm kiếm. Giờ đây, bạn sẽ thấy nhãn **Tìm thấy** và bộ đếm thời gian.
- Trước đây, các vị trí WSL có thể xuất hiện nhầm trong danh sách đích sao chép. Giờ đây, SpaceTide chỉ cho phép đọc ở những vị trí này. Bạn không thể đổi tên, di chuyển hay xóa mục tại đó, kể cả khi xóa tệp trùng lặp.
- Khi chuyển sang chế độ khác trong phần **Theo cấp độ thư mục** ở mục Cài đặt, có thể phần cuối của trang sẽ không hiển thị. Vị trí cuộn hiện sẽ tự động điều chỉnh khi các màu sắc của cấp độ biến mất.
- Trước đây, sau khi bạn nhấn **Tạm dừng**, số bản sao thừa vẫn tiếp tục tăng trong một lúc.
- Sau khi thực hiện tìm kiếm trùng lặp, danh sách có thể bắt đầu từ giữa, và với nhiều tệp có màu sắc khác nhau, chú thích dưới bản đồ có thể bỏ qua loại tệp phổ biến nhất.
- Khi cần quyền quản trị viên để sao chép hoặc di chuyển, SpaceTide sẽ yêu cầu quyền đó và tự thực hiện. Trước đây, nó sẽ chuyển việc này cho File Explorer hoặc đề nghị khởi động lại. Điều này hữu ích khi bạn dán trong File Explorer, trong **Trình quản lý tệp**, **Sử dụng ổ đĩa** và khi sử dụng chức năng **Sao chép / Di chuyển**, đặc biệt khi chỉ một số tệp cần quyền đó. Một thư mục mới, một hình ảnh đã dán và các tệp lấy ra từ một kho lưu trữ có thể được đưa vào một thư mục như Program Files theo cách tương tự. Việc cắt một tệp được bảo vệ trước đây sẽ để lại bản gốc với lý do không chính xác.
- Sau khi SpaceTide tự thực hiện một số thay đổi, chẳng hạn như xóa các tệp hoặc làm trống Thùng rác, lần **Cập nhật** tiếp theo có thể quét lại toàn bộ ổ đĩa. Trên một ổ cứng lớn, quá trình này mất khoảng nửa phút. Giờ đây, nó chỉ quét những phần đã thay đổi, giống như khi thực hiện ở các thời điểm khác, kể cả khi bạn đóng SpaceTide sau khi thực hiện thay đổi và khởi động lại chương trình.
- Một tìm kiếm sử dụng biểu thức chính quy có thể kết thúc bằng thông báo “Biểu thức này mất quá nhiều thời gian để xử lý một số tên”, đặc biệt khi các tên đó rất dài, ví dụ như trong các thư mục của Windows. Hiện tại, những tên như vậy cũng được tìm kiếm giống như các tên khác, nhưng nhanh hơn nhiều lần.
- Việc di chuyển hàng nghìn tệp riêng lẻ đến một thư mục khác trên cùng một ổ đĩa có thể mất vài phút. Giờ đây, thao tác này chỉ mất vài giây và chức năng **Hoàn tác** của thao tác di chuyển đó cũng nhanh gấp đôi.
- Trước đây, nhấn **Ctrl+Z** ngay sau khi sao chép, tạo thư mục hoặc xóa vĩnh viễn có thể hoàn tác một thao tác cũ hơn, chẳng hạn như lần di chuyển trước đó. Giờ đây, phím tắt này chỉ hoàn tác thao tác gần nhất. Thao tác cũ vẫn có nút **Hoàn tác** riêng.
- Một ổ đĩa có thể được quét hai lần cùng một lúc, ví dụ như bằng cách sử dụng chức năng **Cập nhật** hoặc một nút trên giao diện **Tổng quan** trong khi quá trình quét đang diễn ra. Hiện tại, mỗi ổ đĩa chỉ được quét một lần tại một thời điểm. Các ổ đĩa khác sẽ bị bỏ qua hoặc chờ đến lượt.
- **Thay đổi trên ổ đĩa** không được ghi nhận mỗi khi thực hiện quét lại. Giờ đây, mỗi lần quét và làm mới đều được tính, dù là quét một ổ đĩa, một thư mục hay nhiều thư mục cùng lúc, và bạn có thể so sánh bất kỳ hai mục nào trong số đó.
- Một lần quét theo lịch trình trên một ổ đĩa không truy cập được đến **PC này** hoặc bất kỳ nhóm nào mà ổ đĩa đó thuộc về, vì vậy phần **Thay đổi trên ổ đĩa** ở đó không hiển thị bất kỳ thông tin mới nào. Hiện tại, ổ đĩa đã được cập nhật và sẽ tiếp tục được cập nhật khi bạn xem và sau khi khởi động lại máy tính.
- Có thể một ổ đĩa đang ở trạng thái ngủ hoặc một ổ đĩa ảo bị thiếu trong danh sách hiển thị. Danh sách hiện tại sẽ kiểm tra các ký tự ổ đĩa xuất hiện mà không có thông báo từ Windows. Chọn **Cập nhật** hoặc nhấn **F5** để làm mới danh sách ổ đĩa mà không làm mất lựa chọn của bạn.
- Với tất cả các ổ đĩa đã được thêm vào lịch trình, SpaceTide sẽ đọc dữ liệu từ các ổ đĩa đó hai lần, và bạn cũng có thể quét chúng cùng lúc, ví dụ như với **PC này**. Mỗi ổ đĩa sẽ được đọc một lần trong mỗi lần quét.
- Các cảnh báo về việc ổ cứng sắp đầy cũng được hiển thị khi quét nhiều ổ cứng cùng lúc.
- Quá trình quét theo lịch trình khi cửa sổ đóng lại mất nhiều thời gian hơn so với khi cửa sổ mở, đồng thời khiến bộ xử lý phải hoạt động liên tục. Hiện tại, quá trình này nhanh hơn nhiều lần và vẫn đảm bảo không làm gián đoạn các tác vụ khác của bạn.
- **Quét theo lịch** hiển thị ba lần quét tiếp theo, ngay cả khi không chọn ổ đĩa nào. Bây giờ, chương trình sẽ thông báo những gì còn thiếu.
- **Tổng quan** cho biết tất cả các ổ đĩa trong một nhóm sẽ được quét khi một trong số chúng được quét. Mỗi ổ đĩa hiện có thời gian riêng.
- Một lần quét nhiều ổ đĩa được gọi là **Quét tiêu chuẩn** trong **Lịch sử quét** ngay khi một trong số chúng được quét theo cách đó, chẳng hạn như Google Drive. Bây giờ, nó hiển thị là **Quét nhanh và tiêu chuẩn**.
- Một ổ đĩa được quét lần đầu tiên mà không có quyền quản trị viên sẽ tiếp tục sử dụng chế độ quét Tiêu chuẩn chậm hơn mỗi khi làm mới, ngay cả khi sau đó SpaceTide chạy với quyền quản trị viên. Lần làm mới tiếp theo sẽ chuyển sang chế độ quét Nhanh và giữ nguyên chế độ này. **Lịch sử quét** cho biết lý do tại sao một lần quét lại là quét Tiêu chuẩn.
- SpaceTide có thể tự động đóng khi cửa sổ thay đổi kích thước trong khi chức năng **Dọn dẹp** đang thực hiện đo lại một mục.
- SpaceTide vẫn mở và hiển thị thông báo lỗi khi Windows đăng xuất hoặc khi cài đặt bản cập nhật, đồng thời nó cũng hỏi bạn muốn làm gì khi đóng chương trình.
- Khi bạn dán nhiều lần trong File Explorer, có thể xảy ra trường hợp một thao tác dán được thực hiện quá nhanh sẽ không xuất hiện trong danh sách các thao tác đã thực hiện và sẽ mở ra một cửa sổ riêng.
- Hai bản cập nhật liên tiếp mà không cần khởi động lại Windows có thể khôi phục một phần tính năng sao chép cũ trong File Explorer khi máy được khởi động lại. Hiện tại, quá trình cài đặt đã ngăn chặn điều này.
- Ban đầu, SpaceTide được cài đặt bằng tiếng Anh, ngay cả khi bạn đã chọn một ngôn ngữ khác trong quá trình cài đặt. Giờ đây, nó sẽ mở ra bằng ngôn ngữ bạn đã chọn.
- **Kiểu tệp** được đếm bao gồm tệp trang và tệp chế độ ngủ đông của Windows, được coi là **Chương trình**, hoặc tất cả các trình điều khiển, được coi là **Hệ thống**. Mỗi loại được đếm theo vị trí hiện tại của nó, giống như trên bản đồ bên cạnh.
- Khi bạn nhấp vào **Xóa** trên bản đồ, nó sẽ mở thư mục chứa các tệp mà bạn đã liệt kê, nhưng sau đó vẫn giữ nguyên thư mục đó ngay cả khi danh sách trở nên trống rỗng. Bây giờ, nó sẽ hiển thị lại tất cả các tệp.
- Sau khi bạn mở **Thay đổi trên ổ đĩa**, việc chọn giao diện khác khiến một số màu của giao diện cũ vẫn còn hiển thị trên các trang khác.
- Trong tiếng Ả Rập, tiếng Ba Tư và tiếng Urdu, tỷ lệ phần trăm dung lượng đã dùng trong **Tổng quan** khó đọc khi đường mực nước trên hình ổ đĩa chạy ngang qua các chữ số.
- **Tình trạng ổ đĩa** hiện tại có thể đọc thông tin của ổ cứng và ổ SSD SATA trong hầu hết các hộp đựng USB và các thiết bị chứa nhiều ổ (DAS), bao gồm cả nhiệt độ và các giá trị SMART. Để kiểm tra các ổ đĩa này, SpaceTide cần được chạy với quyền quản trị viên.
- Sau khi quét nhanh, SpaceTide từng nhận nhầm các tệp và thư mục trong OneDrive, Dropbox và Box là liên kết. Khi di chuyển sang ổ đĩa khác, các tệp này bị bỏ qua và bạn không thể đổi tên các thư mục đó.
- Trước đây, nếu bạn xóa một trong nhiều tên của một tệp (liên kết cứng), kích thước tệp sẽ biến mất sau lần làm mới tiếp theo. Giờ đây, kích thước hiển thị bên cạnh tên còn lại.
- Tính năng **Đổi tên** có thể bỏ qua một tệp nếu tên của tệp đó chỉ khác nhau ở chữ hoa và chữ thường, trong trường hợp một tệp khác muốn sử dụng cùng tên đó.
- Trong trình quản lý tệp, việc nhấp vào khung **Xem thử** đã thu gọn không còn làm thay đổi khung đang hoạt động.
- Trong trình quản lý tệp, hình ảnh của một bức tường ảnh có thể chuyển thành các biểu tượng đơn giản khi kích thước của khung hiển thị thay đổi.
- Danh từ sau số đếm hiện có dạng đúng trong tiếng Nga, Ukraina, Ba Lan, Séc, Slovakia, Serbia, Croatia và Romania. Ví dụ, trong tiếng Nga, ứng dụng hiển thị “3 файла” thay cho “3 файлов”.
- Khi quét dung lượng trống trên ổ đĩa, **Khôi phục** không còn bị treo khi gặp tệp ZIP bị hỏng.
- Trong kết quả tìm kiếm, các tùy chọn như **7 ngày qua**, **30 ngày qua** và các tùy chọn tương tự trước đây cũng hiển thị các tệp có ngày trong tương lai. Hiện tại, các tệp này đã bị loại bỏ khỏi kết quả.
- Khi bạn so sánh nội dung của hai thư mục, một tệp không thể đọc được sẽ được liệt kê là **Đã đổi**. SpaceTide cho biết hiện tại tệp đó không thể đọc được.
- Nếu SpaceTide không thể đọc được dữ liệu của các bài kiểm tra tốc độ trước đó trong một khoảng thời gian ngắn, bài kiểm tra tiếp theo sẽ bắt đầu một bản ghi mới và kết quả trước đó sẽ bị mất. Hiện tại, dữ liệu này đã được lưu giữ.
- Dung lượng còn lại của ổ đĩa gần đầy có thể xem được trong mọi giao diện. Trong các giao diện sáng và giao diện độ tương phản cao, phần dung lượng còn lại hiển thị màu tối trên nền tối của ổ đĩa đã chọn.
- Chế độ xem trước của trình quản lý tệp trong phần Cài đặt giờ đây hiển thị tốt trên các cửa sổ có kích thước nhỏ, ngay cả khi cột Tên có chiều rộng lớn.

[SpaceTide](../readme/README.vi.md) · [English](../../CHANGELOG.md)
