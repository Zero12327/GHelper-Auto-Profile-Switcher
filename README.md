# G-Helper Auto Profile Switcher

A lightweight Windows application that automatically switches [G-Helper](https://github.com/seerge/g-helper) profiles based on the currently running processes.

## Features
- **Automatic Profile Switching:** Seamlessly switch to a specific G-Helper profile (Silent, Balanced, or Turbo) when a designated application (like a game) is running.
- **Mode Switch Delay & Debounce:** Configure separate switch-in (launch/upgrade) and switch-back (exit/downgrade) delays with automatic cancellation if a process quickly restarts, plus an optional live countdown display in the UI and system tray.
- **Dedicated Settings Window:** Customize switch delays, status visibility toggles, sync behavior, rule priority, and battery power rules.
- **Flexible Sync & Rule Priority:** Choose between switching only on match state changes (allowing temporary manual G-Helper overrides) or always enforcing the target mode, and pick either performance priority (`Turbo > Balanced > Silent`) or list order.
- **AC / Battery Power Awareness:** Optionally set a separate default profile on battery and prevent automatic Turbo switching while unplugged.
- **Flexible App Rule Management:** Add profiles from running apps (with live search and optional background process listing), by browsing an `.exe` file, or by typing a process name manually; enable/disable or reorder rules without deleting them.
- **System Tray & Single Instance:** Runs quietly in the background with live mode/rule status in the tray tooltip and menu, prevents duplicate instances, and warns if G-Helper is not running or requires matching Administrator privileges.
- **Start with Windows & Pause Timer:** Launch automatically on boot (with executable path verification) and temporarily or permanently pause switching without closing the app.

## Requirements
- Windows OS
- .NET 10.0 Desktop Runtime
- [G-Helper](https://github.com/seerge/g-helper) installed and running.

## Installation
1. Go to the [Releases](../../releases) page.
2. Download the latest version.
3. Extract the files and run `GHelperAutoProfileSwitcher.exe`.

## Building from Source
To build the project yourself:

1. Clone the repository:
   ```bash
   git clone https://github.com/Zero12327/GHelper-Auto-Profile-Switcher.git
   ```
2. Open the project in Visual Studio or use the .NET CLI:
   ```bash
   dotnet build --configuration Release
   ```
3. The executable will be located in the `bin/Release/net10.0-windows/` folder.

## Usage
1. Launch the application.
2. Click **Add App** to pick a running process, browse an `.exe`, or type a process name manually and assign a target mode (`Silent`, `Balanced`, or `Turbo`).
3. Click **Settings** to configure switch-in / switch-back delays, sync behavior, rule priority, battery power rules, and status display options.
4. Check the **Start with Windows** option to run automatically in the background.
5. Minimize or close the window to send it to the system tray.

## ScreenShots
<img width="734" height="555" alt="image" src="https://github.com/user-attachments/assets/6bb8905e-22fd-43d8-94c6-1fd8c360632e" />

<img width="734" height="555" alt="image" src="https://github.com/user-attachments/assets/6c6967ad-754c-413b-a30e-1ad01056efd4" />

## Thx Gemini! : D

## License
MIT License
