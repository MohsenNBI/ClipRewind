# ClipRewind

<div dir="rtl">

برنامهٔ **ClipRewind** تاریخچهٔ کلیپ‌بورد ویندوز را روی کامپیوترتان ذخیره می‌کند. با نگه‌داشتن کلیک راست می‌توانید متن، لینک، عکس یا مسیر فایلی را که قبلاً کپی کرده‌اید، بدون باز کردن پنجرهٔ برنامه دوباره بچسبانید.

</div>

ClipRewind keeps your clipboard history on your PC. Hold the right mouse button to pick and paste an earlier copy. Available in Persian and English for **Windows 10 and 11 (x64)**.

[Download ClipRewind 5.1 for Windows](https://github.com/MohsenNBI/ClipRewind/raw/main/downloads/ClipRewind-5.1.zip) · [SHA-256](downloads/SHA256SUMS) · [راهنمای فارسی](Guide.txt)

<div dir="rtl">

## چسباندن سریع با کلیک راست

فرض کنید بعد از کپی کردن متن «طرح اولیه آماده است…» چند عکس و لینک هم کپی کرده‌اید. برای فرستادن همان متن در یک پیام، این سه مرحله را انجام دهید.

1. داخل کادر پیام کلیک کنید تا نشانگر تایپ آنجا قرار بگیرد.
2. **دکمهٔ راست ماوس را حدود نیم‌ثانیه نگه دارید** تا منوی «چسباندن سریع» کنار نشانگر باز شود.
3. دکمه را نگه دارید، با چرخ ماوس در فهرست بگردید و روی متن دلخواه **دکمه را رها کنید**. ردیف بنفش در تصویر زیر نشان می‌دهد کدام مورد چسبانده می‌شود.

</div>

<p align="center">
  <img src="docs/quick-paste-fa.png" width="390" alt="منوی چسباندن سریع ClipRewind با متن انتخاب‌شده در ردیف بنفش">
</p>

<div dir="rtl">

برای لغو، دکمه را بیرون از منو رها کنید. برای تغییر زمان انتظار یا خاموش کردن این قابلیت، در **تنظیمات** گزینهٔ **نگه‌داشتن کلیک راست** را انتخاب کنید.

</div>

**Quick paste**

Click in the destination field, then hold the right mouse button for about half a second. Keep holding and scroll through your history. Release over the highlighted item to paste it, or outside the menu to cancel.

## شروع کار

فایل فشرده را کامل استخراج کنید و **ClipRewind.exe** را اجرا کنید. اگر از نسخهٔ قبلی استفاده می‌کنید، ابتدا از منوی کنار ساعت «خروج» را بزنید. تاریخچه و تنظیمات قبلی همچنان در دسترس‌اند.

- با **Ctrl+F** متن، پیوند یا مسیر فایل را پیدا کنید. فیلترهای تاریخ، نوع و سنجاق را می‌توانید با هم ترکیب کنید.
- برای انتخاب یک روز یا بازه، «همهٔ تاریخ‌ها» و سپس «بازهٔ دلخواه» را بزنید.
- برای جلوگیری از ثبت اطلاعات حساس، پیش از کپی کردن، ثبت خودکار را متوقف کنید.

![انتخاب تاریخ در حالت شب](docs/fa-night-dates.png)

## What's new in 5.1

اگر هنگام باز بودن منو، ویندوز رها شدن دکمه را به برنامه اطلاع ندهد، با نگه داشتن دوبارهٔ کلیک راست می‌توانید فهرست را باز کنید. برای ارتقا از نسخه‌های ۱٫۵ و ۵٫۰، روی آیکون برنامه کنار ساعت راست‌کلیک کنید و «بررسی به‌روزرسانی» و سپس «نصب آپدیت» را بزنید.

- Holding right-click again clears an interrupted gesture. A stale menu closes without pasting.
- Quick Paste now reconnects to the mouse after sleep, session changes or missed mouse events.
- Both 1.5 and 5.0 can update to 5.1 from the system tray.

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

The release script places the ZIP beside the project directory. GitHub releases should use a matching tag and asset, for example **v5.1** and **ClipRewind-5.1.zip**.

[Dastkhat](https://github.com/dastyar-io/dastkhat-font) font files are distributed under the [SIL Open Font License](Source/Fonts/OFL.txt).
