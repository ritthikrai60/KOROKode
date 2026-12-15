# KoroQrScanner

A Windows desktop **Webcam QR Code & Barcode Scanner** (running silently in the System Tray) powered by **ZXing.Net** (the .NET port of [zxing/zxing](https://github.com/zxing/zxing)) and **OpenCvSharp4**.  
Designed to scan bank transfer slips, PromptPay QRs, bill payments, and standard 1D/2D barcodes, **parse structured text fields**, and **auto-type directly into the currently focused input field** (Excel, POS, ERP, or browser forms) without stealing window focus.

---

## Utility & Benefits

- **No Dedicated Hardware Scanner Required:** Works with any laptop built-in camera or standard USB webcam.
- **Eliminates Manual Data Entry & Typos:** Automatically extracts key fields (bank name, transaction reference, PromptPay ID, amount, etc.) and types them into your target fields with `{TAB}` / `{ENTER}` navigation.
- **Zero Focus Interruption:** The floating scanner overlay uses `WS_EX_NOACTIVATE`, keeping your cursor locked inside Excel, POS, or your web form while scanning.
- **Duplicate Slip Protection:** Detects repeated `Transaction Ref` / code scans within a configurable time window and maintains a local scan history.
- **Reliable Across Any Windows PC:** Uses DirectShow COM device enumeration to filter out virtual cameras (OBS, DroidCam, etc.) and automatically select the real primary webcam.

---

## Tech Stack & Libraries Used

| Category | Technology / Library | Version | Role in Project |
| :--- | :--- | :--- | :--- |
| **Runtime & Language** | .NET 8 / C# (`net8.0-windows`) | `8.0` | Core Windows application runtime & self-contained single-file publishing |
| **Desktop UI & Tray** | Windows Forms (WinForms) | Built-in (.NET 8) | 4-tab settings UI, System Tray (`NotifyIcon`), Per-Monitor V2 DPI |
| **QR / Barcode Engine** | `ZXing.Net` | `0.16.9` | Decodes `QR_CODE`, `CODE_128`, `CODE_39`, `EAN_13`, `EAN_8`, `UPC_A`, `ITF`, `PDF_417`, `DATA_MATRIX`, `AZTEC` |
| **Camera & Image Processing** | `OpenCvSharp4` + `OpenCvSharp4.runtime.win` + `OpenCvSharp4.Extensions` | `4.10.0.20241108` | Webcam frame capture, `Mat` ↔ `Bitmap` conversion, and CLAHE contrast enhancement for screen glare |
| **Windows Native APIs** | DirectShow COM (`ICreateDevEnum`), Win32 `RegisterHotKey`, Win32 `SendInput` (`KEYEVENTF_UNICODE`), `WS_EX_NOACTIVATE`, Registry `HKCU\...\Run` | Win32 / COM | OS-level camera discovery, global hotkeys, layout-independent Unicode typing, Run at Startup |
| **Testing** | `xUnit` + `Microsoft.NET.Test.Sdk` | `2.9.2` / `17.11.1` | Unit tests for parsers, camera selection, and ZXing round-trip decoding |

---

## Origin & Architecture

This project builds on the open-source **[zxing/zxing](https://github.com/zxing/zxing)** decoding ecosystem via **`ZXing.Net`** on `.NET 8`, engineered specifically to solve common pain points of webcam-based desktop scanning on Windows:

1. **Virtual Cameras Hijacking Index 0:** Naive `VideoCapture(0)` calls often open OBS Virtual Camera or DroidCam instead of the physical webcam. `KoroQrScanner` queries DirectShow COM metadata and scores physical devices above virtual ones.
2. **Focus Stealing on Hotkey Press:** Popping up a normal window pulls focus away from Excel/POS inputs. `ScannerOverlayForm` prevents activation via `WS_EX_NOACTIVATE`.
3. **Keyboard Layout Corruption:** `SendKeys` breaks when a non-English keyboard layout (such as Thai) is active. `AutoTypeService` uses Win32 `SendInput` with `KEYEVENTF_UNICODE` to inject UTF-16 code units directly.
4. **Mobile Screen Glare:** Banking slips are frequently scanned off phone screens. A second-pass Grayscale + CLAHE contrast enhancement improves decode rates under glare.

```text
KOROkode/
├── KoroQrScanner.sln
├── KoroQrScanner/
│   ├── Program.cs                        # Entry point, Single-Instance Mutex, Global Crash Logger, --list-cameras
│   ├── Assets/app.ico                    # Multi-resolution application icon (16/32/48/256 px)
│   ├── Models/
│   │   ├── AppConfig.cs                  # Hotkey, camera preference, OutputMode, and field templates
│   │   ├── CameraDeviceInfo.cs           # Camera metadata (Index, Name, DevicePath, DeviceType, PriorityScore)
│   │   └── ParsedCodeResult.cs           # Structured parse result (CodeType, Fields, UniqueKey, Summary)
│   ├── Services/
│   │   ├── CameraDiscoveryService.cs     # DirectShow COM enumeration + Smart Primary Camera selection
│   │   ├── QrDecoderService.cs           # ZXing.Net multi-pass decoder (Raw BGR24 + Grayscale CLAHE)
│   │   ├── CodeParserService.cs          # EMVCo TLV / Thai Bank Slip / PromptPay / Bill Payment / Template engine
│   │   ├── GlobalHotkeyService.cs        # Win32 RegisterHotKey via hidden NativeWindow
│   │   ├── AutoTypeService.cs            # Win32 SendInput (Unicode / Virtual Key) & Clipboard output
│   │   ├── ConfigService.cs              # config.json persistence & Windows Startup Registry management
│   │   └── HistoryService.cs             # history.json persistence (last 500 scans) & duplicate detection
│   └── UI/
│       ├── TrayApplicationContext.cs     # System Tray icon, context menu, and scan workflow orchestration
│       ├── ScannerOverlayForm.cs         # Focus-preserving bottom-right camera overlay (WS_EX_NOACTIVATE)
│       └── MainSettingsForm.cs           # 4-tab settings UI (Webcam, Hotkey, Parse & Field Output, History & General)
└── KoroQrScanner.Tests/
    ├── CameraDiscoveryServiceTests.cs    # Primary camera ranking & fallback tests
    ├── CodeParserServiceTests.cs         # Thai Bank Slip, PromptPay, Bill Payment, and template tests
    └── QrDecoderRoundTripTests.cs        # End-to-end bitmap generation -> QrDecoderService round-trip tests
```

---

## End-to-End Workflow

```mermaid
flowchart TD
    A["Start KoroQrScanner.exe"] --> B["Single-Instance Mutex & Load config.json"]
    B --> C["DirectShow COM: Enumerate Cameras & Select Primary"]
    C --> D["Register Global Hotkey (Default: F9) & Hide in System Tray (Camera OFF)"]
    D --> E["User clicks target field (Excel / POS / Web) & presses Hotkey"]
    E --> F["Open ScannerOverlayForm (WS_EX_NOACTIVATE, keeps cursor focus)"]
    F --> G["Open Webcam (DSHOW -> MSMF -> ANY) & Read Frame"]
    G --> H{"ZXing Decode Pass 1 (Raw BGR24)"}
    H -- "Not found (even frame)" --> I{"ZXing Decode Pass 2 (Grayscale + CLAHE)"}
    I -- "Not found" --> G
    H -- "Decoded" --> J["CodeParserService.Parse()"]
    I -- "Decoded" --> J
    J --> K["HistoryService: Check Duplicate & Save Entry"]
    K --> L["Format Template -> Ordered OutputSteps (Text / Key / Delay)"]
    L --> M["Close Webcam & Hide Overlay"]
    M --> N["AutoTypeService.Execute() -> SendInput Unicode / Clipboard to Target Field"]
    N --> D
```

---

## How the Logic Works

### 1. Primary Webcam Discovery (`CameraDiscoveryService.cs`)
- **DirectShow COM 1-to-1 Mapping:** Calls `ICreateDevEnum` (`CLSID_VideoInputDeviceCategory`) to read `FriendlyName` and `DevicePath` in exact DirectShow index order (`0, 1, 2, ...`), matching OpenCV's `DSHOW` backend.
- **Virtual Camera Filtering & Priority Scoring:** Matches device names and paths against virtual camera keywords (`obs`, `virtual`, `droidcam`, `nvidia broadcast`, `snap camera`, `manycam`, `iriun`, etc.) and assigns priority scores:
  - `Integrated` = `100`
  - `USB Webcam` (`usb#` / `vid_`) = `90`
  - `Video Device` (other physical cameras) = `75`
  - `Virtual Camera` = `10`
- **Preferred + Auto-Fallback:** Uses the user's saved `DevicePath` from `config.json` when connected; if unplugged, automatically falls back to the highest-scoring physical camera.
- **Capture Backend Fallback:** `OpenCapture(index)` tries `VideoCaptureAPIs.DSHOW`, then falls back to `MSMF` and `ANY`, requesting `1280x720` resolution.

### 2. Multi-Pass QR & Barcode Decoding (`QrDecoderService.cs`)
- Configures `ZXing.Net` `BarcodeReaderGeneric` with `TryHarder = true`, `TryInverted = true`, `AutoRotate = true`, and `PureBarcode = false`.
- **Pass 1 (Fast Path):** Copies contiguous `BGR24` bytes from `OpenCvSharp.Mat` into `RGBLuminanceSource(buffer, width, height, BGR24)`.
- **Pass 2 (Glare & Low-Contrast Path):** On alternate frames (`_frameCounter % 2 == 0`), if Pass 1 fails, converts the frame to Grayscale and applies `Cv2.CreateCLAHE(clipLimit: 2.5, tileGridSize: 8x8)` to recover QR contrast on bright phone screens or faded paper slips.

### 3. Format-Aware Parsing & Template Engine (`CodeParserService.cs`)
`Parse(rawText, barcodeFormat)` identifies the payload format in order of specificity:
1. **Thai Bill Payment (`ThaiBillPayment`):** Payloads starting with `|` are split by `\r`/`\n` to extract `tax_id` (first 13 digits), `suffix`, `ref1`, `ref2`, and `amount` (converted from satang to `0.00`).
2. **Thai Bank Slip MiniQR (`ThaiBankSlip`):** Parses outer EMVCo TLV tags; if Tag `00` contains a nested TLV with Subtag `00 == "000001"`, Subtag `01` (3-digit bank code), and Subtag `02` (transaction reference), maps the bank code across 19 Thai banks and validates **CRC16-CCITT** on Tag `91`.
3. **PromptPay / EMVCo Merchant QR (`PromptPayQR`):** Parses EMVCo TLV payloads starting with Tag `00 == "01"`, extracting account/biller details from Tag `29` or `30` along with Tag `54` (`amount`), Tag `53` (`currency`), Tag `59` (`merchant_name`), and validating CRC16 on Tag `63`.
4. **Generic QR / 1D Barcode (`Generic`):** Populates `raw`, `format`, `timestamp`, and `url_host` for HTTP/HTTPS URLs.

`FormatTemplate(template, result)` tokenizes placeholders using `\{([^}]+)\}` into ordered `OutputStep` items: `Text`, `Key` (`{TAB}`, `{ENTER}`, `{ESC}`, `{SPACE}`), and `Delay` (`{DELAY:ms}`).

### 4. Focus-Preserving Overlay & Unicode Auto-Type (`ScannerOverlayForm.cs` & `AutoTypeService.cs`)
- **Focus Preservation:** `ScannerOverlayForm` overrides `ShowWithoutActivation => true` and applies `WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW` so Windows never moves input focus away from the user's active field.
- **Layout-Independent Typing:** After closing the camera and waiting ~80ms, `AutoTypeService` uses Win32 `SendInput` with `KEYEVENTF_UNICODE` for text segments (correctly typing Thai, English, digits, and symbols regardless of active keyboard layout) and virtual key codes for `{TAB}` / `{ENTER}` (or `Ctrl+V` / Clipboard depending on `OutputMode`).

### 5. Global Hotkey & Duplicate Guard (`GlobalHotkeyService.cs` & `HistoryService.cs`)
- **Global Hotkey:** Uses a hidden `NativeWindow` calling Win32 `RegisterHotKey` with `MOD_NOREPEAT` (`0x4000`) and listening for `WM_HOTKEY` (`0x0312`), supporting both single keys (`F9`) and combinations (`Ctrl + Shift + Q`).
- **Duplicate Detection:** Generates a `UniqueKey` per scan (e.g. `SLIP:004:20261215...`) and checks against the rolling 500-entry `history.json` within `DuplicateWindowMinutes`, raising a System Tray warning if a duplicate is scanned.

---

## Features

- **Automatic Primary Webcam Selection:** Filters out virtual cameras and remembers your preferred `DevicePath` with automatic fallback.
- **Single-Key or Combination Global Hotkeys:** Easy Key Recorder box in Settings with conflict detection.
- **System Tray Resident App:** Stays out of the way in the bottom-right tray; webcam stays off until triggered.
- **Format-Aware Slip & Barcode Parsing:** Built-in support for Thai Bank Slip MiniQR, PromptPay EMVCo QR, Thai Bill Payment, and generic QR/1D barcodes.
- **Customizable Field Templates & Live Test Parser:** Map parsed fields to `{TAB}`/`{ENTER}` sequences and test payloads directly in Settings.
- **Duplicate Scan Warning & History Log:** View, copy, or clear recent scans.
- **Run at Startup:** Optional toggle to launch automatically with Windows.
- **Portable Single-File `.exe`:** Self-contained `win-x64` release with crash logging (`crash.log`).

---

## How to Use

### 1. Launching & System Tray Controls
1. Run `KoroQrScanner.exe` (or `dotnet run`). The app starts minimized in the Windows **System Tray** (bottom-right corner).
2. **Double-click** the tray icon or right-click → **Settings & Devices** to open the configuration window.
3. Tray context menu options:
   - **Scan QR / Barcode Now (`F9`)** — Opens the floating scanner immediately.
   - **Settings & Devices** — Opens the 4-tab settings window.
   - **Switch Webcam** — Quickly switch between connected cameras.
   - **Pause Hotkey** — Temporarily disable the global hotkey.
   - **Exit** — Exits the application completely (clicking `✕` on Settings only hides it back to the tray).

### 2. Scanning Into a Target Field (Excel / POS / Web Form)
1. Click inside the target input field where data should be entered.
2. Press the global hotkey (default: **`F9`**).
3. Point the QR code or barcode into the bottom-right scanner frame.
4. Once decoded, the camera closes automatically and the parsed fields are typed into your focused input.

### 3. Managing Cameras & Hotkeys
- **`Webcam` tab:** Inspect all detected cameras, click **Start Camera Preview** to test video feed, click **Use Selected Camera** to pin a specific device, or click **Auto-Select Primary** to reset to automatic selection.
- **`Hotkey` tab:** Click the recorder box, press any single key or key combination, and click **Save Hotkey**.

### 4. Customizing Field Templates
Go to the **`Parse & Field Output`** tab, choose a code format (`ThaiBankSlip`, `PromptPayQR`, `ThaiBillPayment`, `Generic`), edit the template, and test sample payloads in **Test Parser**.

| Placeholder | Description | Supported Formats |
| :--- | :--- | :--- |
| `{bank_name}` | Thai bank name (e.g., `ธนาคารกสิกรไทย`) | `ThaiBankSlip` |
| `{bank_short}` | Bank short code (e.g., `KBANK`, `SCB`, `BBL`) | `ThaiBankSlip` |
| `{bank_code}` | 3-digit bank code (e.g., `004`, `014`) | `ThaiBankSlip` |
| `{trans_ref}` | Slip transaction reference ID | `ThaiBankSlip` |
| `{promptpay_id}` | Phone number / National ID / Biller ID | `PromptPayQR` |
| `{amount}` | Amount formatted to 2 decimal places | `PromptPayQR`, `ThaiBillPayment` |
| `{tax_id}` | 13-digit biller Tax ID | `ThaiBillPayment` |
| `{ref1}`, `{ref2}` | Reference 1 and Reference 2 | `PromptPayQR`, `ThaiBillPayment` |
| `{raw}` | Full raw decoded payload | All formats |
| `{TAB}`, `{ENTER}`, `{SPACE}`, `{ESC}` | Simulates keyboard key presses | All formats |
| `{DELAY:100}` | Pauses output for N milliseconds | All formats |

### 5. Enabling Run at Startup
1. Open **Settings & Devices** → **`History & General`** tab.
2. Check **`Start with Windows`** and click **`Save General Settings`**.

### 6. Building & Testing from Source
```powershell
# Run unit & round-trip tests
dotnet test -c Release KoroQrScanner.sln

# Run from source
dotnet run --project KoroQrScanner\KoroQrScanner.csproj

# List detected webcams on this machine
dotnet run --project KoroQrScanner\KoroQrScanner.csproj -- --list-cameras

# Publish compressed portable single-file .exe (win-x64)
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

**Q: Why does Thai Bank Slip parsing extract the bank and `trans_ref` without the transfer amount or sender name?**  
A: Under the Bank of Thailand (BOT) MiniQR specification, the QR code printed on a bank slip only stores `Bank Code`, `Transaction Reference`, and `CRC`. Transfer amounts and account names are not embedded in the QR itself and require a bank/slip-verification API lookup.

**Q: How does it avoid selecting OBS Virtual Camera or DroidCam on machines with multiple cameras?**  
A: `CameraDiscoveryService` enumerates cameras via DirectShow COM (`ICreateDevEnum`), identifies virtual cameras by name/device path keywords, and ranks physical `Integrated` and `USB Webcam` devices ahead of virtual cameras.

**Q: Will Auto-Type break if my Windows keyboard is switched to Thai?**  
A: No. In the default **Auto-Type at Cursor** mode, `AutoTypeService` uses Win32 `SendInput` with `KEYEVENTF_UNICODE`, which sends Unicode characters directly independent of the active input language.

**Q: Why does Windows SmartScreen show "Windows protected your PC" on another computer?**  
A: The published executable is not signed with a commercial Code Signing Certificate. Click **More info** → **Run anyway** (and optionally verify the SHA-256 checksum in `SHA256SUMS.txt`).

**Q: What if a fresh Windows PC reports a missing `OpenCvSharpExtern.dll` error?**  
A: Install **Microsoft Visual C++ 2015–2022 Redistributable (x64)** from Microsoft on that machine.

**Q: Where are configuration, scan history, and crash logs stored?**  
A: In `%LocalAppData%\KoroQrScanner\` (`config.json`, `history.json`, and `crash.log` if an unexpected error occurs).

**Q: Why isn't the compiled `.exe` committed directly to Git?**  
A: The self-contained single-file `.exe` is ~102 MB, exceeding GitHub's 100 MB file size limit. Build it anytime using the `dotnet publish` command above or distribute it via GitHub Releases.
