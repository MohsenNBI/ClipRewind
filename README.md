# ClipRewind

A local clipboard history for **Windows 10 and 11, x64** with Persian and English interfaces.

[Download ClipRewind 1.5 for Windows](https://github.com/MohsenNBI/ClipRewind/raw/main/downloads/ClipRewind-1.5.zip) · [SHA-256](downloads/SHA256SUMS) · [راهنمای فارسی](Guide.txt)

## شروع کار

فایل فشرده را کامل استخراج کنید و **ClipRewind.exe** را اجرا کنید. اگر از نسخهٔ قبلی استفاده می‌کنید، ابتدا از منوی کنار ساعت «خروج» را بزنید. تاریخچه و تنظیمات قبلی همچنان در دسترس‌اند.

- با **Ctrl+F** متن، پیوند یا مسیر فایل را پیدا کنید. فیلترهای تاریخ، نوع و سنجاق را می‌توانید با هم ترکیب کنید.
- برای انتخاب یک روز یا بازه، «همهٔ تاریخ‌ها» و سپس «بازهٔ دلخواه» را بزنید.
- کلیک راست را در کادر مقصد نگه دارید و روی ردیف دلخواه رها کنید. رها کردن بیرون منو چسباندن را لغو می‌کند.
- برای جلوگیری از ثبت اطلاعات حساس، پیش از کپی کردن، ثبت خودکار را متوقف کنید.

![انتخاب تاریخ در حالت شب](docs/fa-night-dates.png)

## What's new in 1.5

- Date and content filters open below their buttons, with keyboard navigation, a visible selection mark and colors matched to the active theme.
- Right-clicks in the Windows notification area bypass the quick-paste delay. A dedicated message loop handles the tray menu while the history window is busy.
- If you used an earlier build numbered 5.0, install this 1.5 package manually once. Its version number is lower, so the older updater will skip it.

![Content filters in light mode](docs/en-day-types.png)

## Run

Extract the complete ZIP and run **ClipRewind.exe**. Keep **Gesture.dll** and **Fonts** next to the executable. The app needs .NET Framework 4.8 and an interactive Windows desktop. Exit any previous instance from the system tray first. Closing the window keeps the app running in the tray.

## Privacy

Clips are stored locally in encrypted files under **%LOCALAPPDATA%\NavaClip**. Keep the vault key with the history. Settings such as the custom sound path are stored separately in plain XML. File copies retain paths. Search covers the first 4,096 characters.

Screen capture protection depends on the Windows version and the capture tool. It does not cover other apps after pasting. Other apps on the same desktop may read the system clipboard. Pause capture before copying sensitive data. The About page and the tray menu can request the latest public release from GitHub.

## Build and test

Use a Windows x64 desktop with .NET Framework 4.8, PowerShell, Rust stable MSVC, and the Visual C++ build tools.

~~~powershell
.\Source\build.ps1 test
~~~

Tests use temporary history and synthetic clipboard data. To build and package a version, run the following from the project root.

~~~powershell
.\Source\release.ps1
~~~

The release script places the ZIP beside the project directory. GitHub releases should use a matching tag and asset, for example **v1.5** and **ClipRewind-1.5.zip**.

[Dastkhat](https://github.com/dastyar-io/dastkhat-font) font files are distributed under the [SIL Open Font License](Source/Fonts/OFL.txt).
