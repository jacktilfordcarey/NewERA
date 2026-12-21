# NewERA POS

A native Windows POS application built with C# and Windows Forms.

## Download

Download `dist-native/NewERA-POS.exe`. The executable is self-contained and does not require Node.js or Java.

## Features

- Native Windows touchscreen interface
- Chinese-first menu with optional English translation
- Category-based menu navigation
- Restaurant mode with tables 1-25
- Takeaway mode with customer name and optional phone number
- Menu item, category, and price management
- Local order and menu storage
- Windows receipt-printer support
- Offline operation

## Menu data

`dist-native/menu.json` contains the menu categories and items. The file is stored beside the executable.

## Build

Requires the .NET 8 Windows SDK:

```powershell
dotnet restore .\NewERA.POS.Native\NewERA.POS.Native.csproj
dotnet publish .\NewERA.POS.Native\NewERA.POS.Native.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\dist-native
