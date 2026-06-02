# **TÀI LIỆU ĐẶC TẢ CHI TIẾT HỆ THỐNG (SRS)**

## **DỰ ÁN: WAREHOUSE & LOGISTICS MANAGEMENT SYSTEM (WMS-L)**

### **Phiên bản: MVP \- Tối ưu Kho bãi & Đội xe Phân phối Local**

## **1\. TỔNG QUAN DỰ ÁN VÀ PHẠM VI**

### ---

**1.1 Mục tiêu Hệ thống**

Phát triển một hệ thống web ứng dụng quản lý tổng thể Kho bãi và Vận tải local (Pure WMS & Smart Dispatch), được số hóa và tối ưu hóa bằng AI. Hệ thống loại bỏ hoàn toàn các quy trình rườm rà của container viễn dương, tập trung vào minh bạch hóa luồng hàng, ghép chuyến thông minh, tối ưu hóa thứ tự chất hàng (LIFO) và đảm bảo Chuỗi Trách nhiệm (Chain of Custody) qua E-POD.

### **1.2 Phạm vi MVP (30 ngày)**

* **Tập trung (Core Flow):** Quản lý kho nội bộ chuẩn xác, Quản lý đội xe, AI ghép chuyến xe tải nội địa, Gợi ý thứ tự bốc hàng lên xe, và Quét QR trao nhận (E-POD).  
* **Bỏ qua (Excluded):** Vẽ sơ đồ kho 3D, Luồng quản lý mã chì/niêm phong container (Seal), Tích hợp API vận chuyển bên thứ 3 (GHN/ViettelPost), Native Mobile App.

## **2\. KIẾN TRÚC CÔNG NGHỆ VÀ PHÂN BỔ ĐỘI NGŨ**

* ---

  **Backend API:** ASP.NET Core (Entity Framework Core).  
* **Database:** SQL Server.  
* **Frontend:** Vue.js 3 (Responsive cho Web Admin và Mobile Browser cho Tài xế).  
* **AI Microservices:** Python (bọc bằng API) chạy YOLOv8 (LPR), K-Means (Gom cụm), Bin Packing (Chất hàng), Scikit-Learn.  
* **Đội ngũ (Penta Prime):** 5 nhân sự (2 Backend, 1 Frontend, 2 AI/Python).

## **3\. NGUYÊN TẮC THIẾT KẾ CỐT LÕI (HYBRID & AUDIT)**

### ---

**3.1 Nguyên tắc Fallback Thủ công (Hybrid Fallback)**

* **AI điền hộ (Auto-populate):** Nhận diện biển số (LPR) tự động điền vào Input nhưng luôn ở trạng thái có thể chỉnh sửa (Editable).  
* **Bắt buộc Manual khi lỗi:** Nếu AI đọc mờ/sai, nhân viên kho click xóa và gõ tay.  
* **Lưu log:** Hệ thống lưu vết rõ ràng nguồn gốc dữ liệu là do AI (AUTO) hay người nhập (MANUAL).

### **3.2 Nguyên tắc Dấu vết Kiểm toán (Audit Trail Log)**

Mọi biến động dữ liệu tại mọi row bắt buộc phải lưu kèm: Action (Hành động), User\_ID (Người thao tác), Timestamp (Thời gian), và Input\_Method (Auto/Manual).

## **4\. CHI TIẾT CÁC MODULE CHỨC NĂNG VÀ QUY TRÌNH NGHIỆP VỤ**

### ---

**4.1 Module Quản trị & Phân quyền (Users & ACL)**

* **Admin (Superuser):** Toàn quyền cấu hình và xem Dashboard.  
* **Warehouse Manager (Thủ kho):** Vận hành nhập/xuất, kéo thả ghép chuyến, Cycle Count.  
* **Driver (Tài xế local):** Giao diện Web App Mobile tối giản để xem lộ trình và quét QR E-POD.

### **4.2 Module Nhập Kho (Inbound Operations)**

1. **Tiếp nhận ASN:** Nhận danh sách hàng dự kiến.  
2. **Check-in Cổng (Gate LPR):** Camera cổng quét biển số. Backend query đơn hàng Pending gắn với xe.  
3. **Dỡ hàng & 2 Ảnh Bằng chứng:** Ép buộc thủ kho chụp đủ **2 ảnh** qua app mới cho dỡ hàng:  
   * Ảnh Biển số xe thực tế.  
   * Ảnh Ngoại quan tình trạng thùng hàng mở ra (kiểm tra móp méo, ngấm nước).  
4. **Kiểm đếm & Cất trữ:** Quét mã hàng, so khớp ASN, cộng tồn kho (Qty\_On\_Hand) và ghi Audit Log.

### **4.3 Module Quản lý Kho Nội bộ (Internal WMS)**

1. **Quản lý Trạng thái:** Hàng chia làm Available, Damaged, Returned. Chặn xuất hàng lỗi.  
2. **Kiểm kê & Điều chỉnh:** Tạo phiếu kiểm kê. Thao tác điều chỉnh tồn kho (ADJUST\_PLUS/MINUS) cần Admin duyệt.  
3. **Logistics ngược:** Xử lý hàng hoàn về khu vực cách ly, chờ QC đổi trạng thái mới được tái nhập kho Available.

### **4.4 Module Quản lý Đội xe & Tài xế (Fleet & Driver Management)**

*Cung cấp dữ liệu đầu vào cho AI ghép chuyến và đánh giá hiệu suất nhân sự.*

1. **Quản lý Hồ sơ Xe tải (Vehicle Master Data):** Thêm mới, quản lý các thông số kỹ thuật cốt lõi (Tải trọng tối đa, Thể tích tối đa) để AI có cơ sở tính toán ghép chuyến. Quản lý trạng thái (Sẵn sàng, Đang chạy, Bảo dưỡng).  
2. **Phân tài (Driver Assignment):** Gắn tài khoản tài xế vào phương tiện cụ thể cho mỗi chuyến đi.  
3. **Dashboard KPI & Tính lương:**  
   * **KPI Năng suất (Phụ cấp xăng xe):** Hệ thống tổng hợp quãng đường dự kiến (Estimated\_Distance lấy từ Google Maps API) của các chuyến giao hàng thành công. Tránh việc tài xế cố tình đi lòng vòng để ăn gian số Km.  
   * **KPI Đúng giờ (On-time Delivery):** So sánh thời gian xác nhận giao hàng qua E-POD với thời gian ETA ban đầu để đánh giá mức độ chuyên cần.

### **4.5 Module AI Ghép Chuyến & Tối ưu Chất hàng (Smart Dispatch & LIFO)**

1. **Giữ hàng (Allocation):** Nhận đơn xuất, khóa tồn kho (Qty\_Allocated) chống double-selling.  
2. **AI Gom chuyến (Clustering & Bin Packing):**  
   * Python AI phân tích khối lượng/thể tích đơn hàng và tải trọng xe tải rảnh rỗi.  
   * Sử dụng API Google Maps để gom các đơn hàng có lộ trình gần nhau khít vào một xe (Ví dụ: Xe tải 5 tấn nhận 3 đơn A, B, C).  
3. **AI Tối ưu Đường đi & Bốc xếp (Routing & LIFO Loading):**  
   * Dựa trên kết quả Google Maps, AI xác định thứ tự giao tối ưu: **Kho → A → B → C**.  
   * Hệ thống tự động sinh ra **Danh sách bốc hàng LIFO (Vào sau \- Ra trước)** ngược lại: **Yêu cầu nhân viên bốc hàng C vào góc xe trước → B → A ở ngoài cùng cửa xe**. Giúp tài xế đến điểm A mở cửa là lấy được ngay.  
4. **Kéo thả Kế hoạch (Kanban Board):** Manager có thể dùng chuột kéo thả đơn hàng sang xe khác nếu không muốn theo gợi ý AI.  
5. **Xuất kho:** Chốt danh sách, bấm "Xe xuất bến". Trừ tồn kho cứng.

### **4.6 Module Vận tải & E-POD (Chốt Chuỗi Trách nhiệm)**

1. **Chụp ảnh Bằng chứng giao:** Tài xế đến điểm giao, bắt buộc chụp 1 ảnh bảng hiệu hoặc đại diện điểm nhận.  
2. **Mã QR Trao tay (Dynamic Token):** Tài xế bấm app sinh mã QR chứa token dùng 1 lần (TTL 15 phút).  
3. **Xác thực Geofencing (Haversine):** Khách hàng/NPP quét QR. Backend xác nhận GPS (bán kính \< 500m).  
4. **Đóng lệnh:** Ghi log vào Custody\_Logs. Hoàn tất chuỗi giao hàng.

## **5\. TÍCH HỢP AI MICROSERVICES (PYTHON)**

---

| Tính năng AI | Giải thuật & Thư viện Python | Phạm vi đầu vào → Đầu ra   |
| :---- | :---- | :---- |
| **Nhận diện Biển số (LPR)** | YOLOv8 / PaddleOCR \+ OpenCV | **In:** Ảnh/Video frame cổng. **Out:** Text biển số → ASP.NET. |
| **Tối ưu Ghép chuyến (Smart Dispatch)** | K-Means (Gom cụm) \+ Bin Packing | **In:** Tải trọng xe, Trọng lượng/Kích thước các đơn. **Out:** Danh sách xe nào chở đơn nào. |
| **Tối ưu Lộ trình & LIFO** | Google Maps API (Directions) \+ LIFO Logic | **In:** Tọa độ các đơn trong 1 chuyến. **Out:** Thứ tự giao hàng (A→B→C) & Danh sách bốc ngược (C→B→A). |
| **Dự báo Nhu cầu (Forecasting)** | Linear Regression / Scikit-Learn | **In:** Lịch sử Transactions. **Out:** Biểu đồ dự báo cảnh báo cạn tồn kho. |

## **6\. KẾ HOẠCH TÁC CHIẾN (ROADMAP 4 WEEKS)**

---

| Sprint | Thủ kho / Admin (Vue.js \+ ASP.NET) | Tài xế / E-POD (Vue.js) | AI Python (Microservice)   |
| :---- | :---- | :---- | :---- |
| **S1 (W1)** | Chốt DB Schema. API Users, Products, Locations. **Thiết kế Master Data Xe tải & Tài xế.** | UI Base cho màn hình Mobile. | Setup API Python, cấu hình model LPR. |
| **S2 (W2)** | Xây luồng Nhập kho (Tải 2 ảnh, Putaway). Logic Internal WMS (Stocktake, Adjust). |  | Test model LPR nhận diện biển số thực tế. |
| **S3 (W3)** | Giao diện kéo/thả Kanban Ghép chuyến. Logic Allocation luồng xuất. | Dựng UI quét QR, Upload ảnh. Tích hợp công thức Haversine (BE). | **Trọng điểm:** Viết API gọi Google Maps. Code thuật toán Routing & LIFO Loading. |
| **S4 (W4)** | Hoàn thiện luồng Hàng Hoàn. Tính năng **Dashboard KPI Tài xế**. | Ráp luồng đóng E-POD. | Code model Forecasting. Hoàn thiện báo cáo AI. |

