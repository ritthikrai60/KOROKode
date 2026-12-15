# KoroQrScanner

โปรแกรมอ่าน **QR Code และ Barcode ด้วย Webcam** สำหรับ Windows (ซ่อนทำงานที่ System Tray) ขับเคลื่อนด้วย **ZXing.Net** (พอร์ต .NET ของ [zxing/zxing](https://github.com/zxing/zxing)) และ **OpenCvSharp4**  
ออกแบบมาเพื่อช่วยสแกนสลิปโอนเงิน, PromptPay, Bill Payment และบาร์โค้ดทั่วไป แล้ว **Parse ข้อมูลแยกเข้า Field ที่เคอร์เซอร์วางอยู่อัตโนมัติ** (Excel, POS, ERP, เว็บฟอร์ม) โดยไม่แย่ง Focus จากหน้าต่างที่กำลังทำงาน

---

## อรรถประโยชน์ (Utility & Benefits)

- **ไม่ต้องซื้อเครื่องสแกน Barcode/QR แยก:** ใช้กล้อง Webcam ที่มีอยู่บนโน้ตบุ๊กหรือ USB Webcam ทั่วไปสแกนได้ทันที
- **ลดการคีย์ข้อมูลผิดพลาดและประหยัดเวลา:** สแกนสลิปโอนเงินหรือบิลแล้วโปรแกรมแยกข้อมูลสำคัญ (เช่น ชื่อธนาคาร, เลขที่อ้างอิงสลิป, รหัสพร้อมเพย์, ยอดเงิน) พิมพ์ลงช่องที่เลือกไว้ให้อัตโนมัติพร้อมกด `Tab` / `Enter` ข้ามช่องให้เอง
- **ไม่แย่ง Focus จากโปรแกรมหลัก:** หน้าต่างกล้องใช้ `WS_EX_NOACTIVATE` ทำให้เคอร์เซอร์ยังอยู่ที่ช่องกรอกข้อมูลเดิมใน Excel, POS หรือเบราว์เซอร์ตลอดเวลา
- **ป้องกันการคีย์สลิปซ้ำ:** มีระบบตรวจจับ `Transaction Ref` / โค้ดซ้ำภายในช่วงเวลาที่กำหนด พร้อมบันทึกประวัติย้อนหลัง
- **ใช้งานได้ทุกเครื่องที่เชื่อมต่อกล้อง:** ระบบค้นหากล้องหลักผ่าน DirectShow COM ช่วยคัดกรองกล้องเสมือน (OBS, DroidCam ฯลฯ) ออกให้โดยอัตโนมัติ ไม่พังเพราะปัญหา Camera Index 0 เป็นกล้องเสมือน

---

## Tech Stack & Libraries Used

| หมวดหมู่ | เทคโนโลยี / ไลบรารี | เวอร์ชัน | หน้าที่ในโปรเจกต์ |
| :--- | :--- | :--- | :--- |
| **Runtime & Language** | .NET 8 / C# (`net8.0-windows`) | `8.0` | โครงสร้างหลักของแอปพลิเคชัน Windows และ Single-file Deployment |
| **Desktop UI & Tray** | Windows Forms (WinForms) | Built-in (.NET 8) | หน้าต่างตั้งค่า 4 แท็บ, System Tray (`NotifyIcon`), Per-Monitor V2 DPI |
| **QR / Barcode Engine** | `ZXing.Net` | `0.16.9` | ถอดรหัส QR Code และ 1D/2D Barcode (`QR_CODE`, `CODE_128`, `CODE_39`, `EAN_13`, `EAN_8`, `UPC_A`, `ITF`, `PDF_417`, `DATA_MATRIX`, `AZTEC`) |
| **Camera & Image Processing** | `OpenCvSharp4` + `OpenCvSharp4.runtime.win` + `OpenCvSharp4.Extensions` | `4.10.0.20241108` | เปิดภาพจากกล้อง, แปลง `Mat` ↔ `Bitmap` และปรับ Contrast (CLAHE) ลดแสงสะท้อนจากจอมือถือ |
| **Windows Native APIs** | DirectShow COM (`ICreateDevEnum`), Win32 `RegisterHotKey`, Win32 `SendInput` (`KEYEVENTF_UNICODE`), `WS_EX_NOACTIVATE`, Registry `HKCU\...\Run` | Win32 / COM | ตรวจจับรายชื่อกล้องจริงระดับ OS, ลงทะเบียนคีย์ลัดทั้งระบบ, พิมพ์ Unicode ข้ามภาษาแป้นพิมพ์, เปิดพร้อม Windows |
| **Testing** | `xUnit` + `Microsoft.NET.Test.Sdk` | `2.9.2` / `17.11.1` | Unit Tests สำหรับ Parser, Camera Selection และ ZXing Round-trip Decoding |

---

## Features

1. **Smart Primary Webcam Discovery (หากล้องหลักได้ทุกเครื่อง):**
   - อ่านรายชื่ออุปกรณ์กล้องตามลำดับ DirectShow จริงของ Windows พร้อมแสดง `Index`, `Device Name`, `Type` (`Integrated` / `USB Webcam` / `Virtual Camera`) และ `Device Path`
   - จัดลำดับความสำคัญอัตโนมัติ: `Integrated` > `USB Webcam` > `Video Device` > `Virtual Camera` (OBS, DroidCam, NVIDIA Broadcast, Snap Camera, ManyCam ฯลฯ)
   - จำ `Device Path` ของกล้องที่ผู้ใช้เลือกไว้ใน `config.json` และสลับกลับไปกล้องหลักอัตโนมัติหากกล้องที่เลือกถูกถอดออก
2. **Global Hotkey (Single Key or Combination):**
   - รองรับทั้งปุ่มเดี่ยว (เช่น `F9`, `F8`, `Pause`) และปุ่มผสม (เช่น `Ctrl + Shift + Q`, `Alt + S`)
   - มีช่อง **Key Recorder** ให้กดปุ่มจริงเพื่อตั้งค่า พร้อมตรวจสอบการชนกับคีย์ลัดอื่นของระบบ
3. **Focus-Preserving Floating Scanner:**
   - ซ่อนตัวอยู่ที่ System Tray มุมขวาล่าง และปิดกล้องไว้เมื่อไม่ได้ใช้งาน
   - เมื่อกด Hotkey จะเปิดหน้าต่างสแกนขนาดเล็กมุมขวาล่างแบบ `WS_EX_NOACTIVATE` พร้อมกรอบเล็ง QR และปิดกล้องอัตโนมัติเมื่อสแกนติดหรือครบเวลาที่ตั้งไว้ (Timeout)
4. **Multi-Pass Decoding for Phone Screens:**
   - เปิดโหมด `TryHarder`, `TryInverted` และ `AutoRotate` ของ `ZXing.Net`
   - ใช้ Grayscale + **CLAHE** (Contrast Limited Adaptive Histogram Equalization) ช่วยอ่านสลิปจากหน้าจอมือถือที่มีแสงจ้าหรือสะท้อน
5. **Format-Aware Parsing & Auto-Type Templates:**
   - **Thai Bank Slip MiniQR (`ThaiBankSlip`):** แยก `bank_code`, `bank_short`, `bank_name` (ชื่อธนาคารภาษาไทย), `trans_ref`, `country`, `crc_valid`
   - **PromptPay / EMVCo QR (`PromptPayQR`):** แยก `promptpay_id`, `amount`, `ref1`, `ref2`, `merchant_name`, `currency`
   - **Thai Bill Payment (`ThaiBillPayment`):** แยก `tax_id`, `suffix`, `ref1`, `ref2`, `amount`
   - **Generic QR / Barcode (`Generic`):** แยก `raw`, `format`, `url_host`, `timestamp`
   - รองรับ 3 โหมดการส่งออก: **Auto-Type Unicode (`SendInput`)**, **Paste via Clipboard (`Ctrl+V`)**, และ **Copy to Clipboard Only**
6. **Duplicate Detection, History & Run at Startup:**
   - แจ้งเตือนเมื่อสแกนสลิป/โค้ดซ้ำในช่วงเวลาที่กำหนด, ดู/คัดลอกประวัติการสแกนล่าสุด และเปิด **Start with Windows** ได้จากหน้าตั้งค่า

---

## How to Use

### 1. การเปิดใช้งานและ System Tray
1. รันไฟล์ `KoroQrScanner.exe` (หรือรันผ่าน `dotnet run`) โปรแกรมจะซ่อนตัวเองอยู่ที่ **System Tray** มุมขวาล่าง
2. **ดับเบิลคลิก** ที่ไอคอน System Tray หรือคลิกขวา → **Settings & Devices** เพื่อเปิดหน้าต่างตั้งค่า
3. เมนูคลิกขวาที่ System Tray ประกอบด้วย:
   - **Scan QR / Barcode Now (`F9`)** — เปิดกล้องสแกนทันที
   - **Settings & Devices** — เปิดหน้าต่างตั้งค่า 4 แท็บ
   - **Switch Webcam** — สลับกล้อง Webcam อย่างรวดเร็ว
   - **Pause Hotkey** — พักการใช้คีย์ลัดชั่วคราว
   - **Exit** — ปิดโปรแกรมถาวร (การกดปิดหน้าต่างตั้งค่า `✕` จะเป็นการซ่อนลง Tray เท่านั้น)

### 2. การสแกนเข้า Field (Excel / POS / Web Form)
1. นำเคอร์เซอร์ไปคลิกในช่องที่ต้องการกรอกข้อมูล (เช่น เซลล์แรกใน Excel หรือช่องกรอก Reference)
2. กดปุ่มคีย์ลัด (ค่าเริ่มต้นคือ **`F9`**)
3. นำ QR Code สลิปหรือ Barcode มาส่องในกรอบหน้าต่างสแกนมุมขวาล่าง
4. เมื่ออ่านติด โปรแกรมจะส่งเสียงแจ้งเตือน, ปิดกล้อง และพิมพ์ข้อมูลตาม Template ลงในช่องที่เลือกให้อัตโนมัติ

### 3. การตั้งค่ากล้องและคีย์ลัด
- **แท็บ `Webcam`:** ดูรายชื่อกล้องทั้งหมด, กด **Start Camera Preview** เพื่อทดสอบภาพ, กด **Use Selected Camera** เพื่อล็อกกล้องที่ต้องการ หรือกด **Auto-Select Primary** เพื่อใช้ระบบเลือกกล้องหลักอัตโนมัติ
- **แท็บ `Hotkey`:** คลิกที่ช่องข้อความ แล้วกดปุ่มที่ต้องการ (ปุ่มเดี่ยวหรือ Combination) จากนั้นกด **Save Hotkey**

### 4. การปรับแต่ง Template และทดสอบ Parse
- ไปที่แท็บ **`Parse & Field Output`** เลือกรูปแบบโค้ด (`ThaiBankSlip`, `PromptPayQR`, `ThaiBillPayment`, `Generic`) แล้วแก้ไข Template หรือคลิกปุ่ม Tag ด้านล่าง
- สามารถวางข้อมูล QR ตัวอย่างในช่อง **Test Parser** เพื่อดูผลลัพธ์ก่อนใช้งานจริง

| Placeholder | คำอธิบาย | ใช้ได้กับรูปแบบ |
| :--- | :--- | :--- |
| `{bank_name}` | ชื่อธนาคารภาษาไทย (เช่น `ธนาคารกสิกรไทย`) | `ThaiBankSlip` |
| `{bank_short}` | ชื่อย่อธนาคาร (เช่น `KBANK`, `SCB`, `BBL`) | `ThaiBankSlip` |
| `{bank_code}` | รหัสธนาคาร 3 หลัก (เช่น `004`, `014`) | `ThaiBankSlip` |
| `{trans_ref}` | เลขที่อ้างอิงสลิป | `ThaiBankSlip` |
| `{promptpay_id}` | เบอร์โทร / เลขบัตร / Biller ID | `PromptPayQR` |
| `{amount}` | ยอดเงิน (ทศนิยม 2 ตำแหน่ง) | `PromptPayQR`, `ThaiBillPayment` |
| `{tax_id}` | เลขประจำตัวผู้เสียภาษี 13 หลัก | `ThaiBillPayment` |
| `{ref1}`, `{ref2}` | หมายเลขอ้างอิง 1 และ 2 | `PromptPayQR`, `ThaiBillPayment` |
| `{raw}` | ข้อความดิบทั้งหมดจาก QR/Barcode | ทุกรูปแบบ |
| `{TAB}`, `{ENTER}`, `{SPACE}`, `{ESC}` | จำลองการกดปุ่มคีย์บอร์ด | ทุกรูปแบบ |
| `{DELAY:100}` | หน่วงเวลา (มิลลิวินาที) ระหว่างการพิมพ์ | ทุกรูปแบบ |

### 5. การเปิดอัตโนมัติพร้อม Windows (Run at Startup)
1. เปิด **Settings & Devices** → แท็บ **`History & General`**
2. ติ๊กถูกที่ **`Start with Windows`** แล้วกด **`Save General Settings`**

### 6. Build & Run from Source (สำหรับนักพัฒนา)
```powershell
# รัน Unit & Round-Trip Tests
dotnet test -c Release KoroQrScanner.sln

# รันโปรแกรมจากซอร์สโค้ด
dotnet run --project KoroQrScanner\KoroQrScanner.csproj

# ตรวจสอบรายชื่อกล้องที่ตรวจพบบนเครื่อง
dotnet run --project KoroQrScanner\KoroQrScanner.csproj -- --list-cameras

# Build เป็นไฟล์ .exe เดี่ยวแบบ Portable (Compressed Self-Contained)
dotnet publish KoroQrScanner\KoroQrScanner.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -p:DebugSymbols=false `
  -o .\release\KoroQrScanner-v1.0.0-win-x64
```

---

## FAQ

**Q: ทำไมในสลิปโอนเงินไทยถึง Parse ได้เฉพาะธนาคารและเลขที่อ้างอิง (`trans_ref`) ไม่มีข้อมูลยอดเงินหรือชื่อผู้โอน?**  
A: ตามมาตรฐาน MiniQR ของธนาคารแห่งประเทศไทย (BOT) ตัว QR Code บนสลิปโอนเงินเก็บเฉพาะข้อมูล `Bank Code`, `Transaction Reference` และ `CRC` เท่านั้น (ไม่ได้เก็บยอดเงินหรือชื่อผู้โอนไว้ใน QR) หากต้องการดึงยอดเงินหรือชื่อผู้โอน-ผู้รับ ต้องเชื่อมต่อ API ตรวจสอบสลิปของธนาคารหรือผู้ให้บริการตรวจสลิปเพิ่มเติม

**Q: ทำไมเปิดโปรแกรมบนเครื่องที่มี OBS Studio / DroidCam แล้วไม่ติดกล้องเสมือน?**  
A: โปรแกรมอ่านรายชื่อกล้องผ่าน DirectShow COM และให้คะแนนความสำคัญโดยคัดกรองคีย์เวิร์ดของกล้องเสมือน (เช่น `obs`, `virtual`, `droidcam`, `nvidia broadcast`) ไปไว้ท้ายสุด ทำให้เลือกกล้องจริง (`Integrated` / `USB Webcam`) เป็นกล้องหลักให้อัตโนมัติ

**Q: ถ้าเปิดแป้นพิมพ์ภาษาไทยอยู่ โปรแกรมจะพิมพ์เพี้ยนไหม?**  
A: ในโหมดเริ่มต้น (**Auto-Type at Cursor**) โปรแกรมใช้ Win32 `SendInput` ร่วมกับ `KEYEVENTF_UNICODE` ซึ่งส่งรหัสตัวอักษร Unicode โดยตรง จึงพิมพ์ได้ถูกต้องทั้งภาษาไทย, อังกฤษ, ตัวเลข และสัญลักษณ์ ไม่ว่าขณะนั้นแป้นพิมพ์จะตั้งเป็นภาษาใดอยู่ก็ตาม

**Q: นำไฟล์ `.exe` ไปเปิดบนเครื่องอื่นแล้วขึ้นหน้าต่างสีฟ้า "Windows protected your PC" (SmartScreen) ต้องทำอย่างไร?**  
A: เนื่องจากไฟล์ `.exe` ยังไม่ได้ Sign ด้วย Code Signing Certificate เชิงพาณิชย์ ให้กด **More info** → **Run anyway** (สามารถตรวจสอบความถูกต้องของไฟล์ด้วยค่า SHA-256 ใน `SHA256SUMS.txt` ได้)

**Q: นำไฟล์ `.exe` ไปรันบนเครื่องที่เพิ่งลง Windows ใหม่แล้วขึ้น Error เกี่ยวกับ `OpenCvSharpExtern.dll`?**  
A: ให้ติดตั้ง **Microsoft Visual C++ 2015–2022 Redistributable (x64)** จากเว็บไซต์ของ Microsoft เพิ่มเติมบนเครื่องนั้น

**Q: ไฟล์ตั้งค่า ประวัติการสแกน และ Log ถูกเก็บไว้ที่ไหน?**  
A: เก็บไว้ในโฟลเดอร์ `%LocalAppData%\KoroQrScanner\` ได้แก่ `config.json`, `history.json` และ `crash.log` (สร้างเฉพาะเมื่อเกิด Error)

**Q: ทำไมใน Git Repository ไม่มีไฟล์ `KoroQrScanner.exe` ที่ Build แล้ว?**  
A: ไฟล์ Self-contained `.exe` มีขนาด ~102 MB ซึ่งเกินขีดจำกัดขนาดไฟล์ 100 MB ของ Git สามารถสั่ง `dotnet publish` ตามคำสั่งด้านบนเพื่อสร้างไฟล์ `.exe` ได้ทันที หรือแจกจ่ายผ่าน GitHub Releases
