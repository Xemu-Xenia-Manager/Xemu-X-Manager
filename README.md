# Xemu X Manager

Xemu X Manager is a desktop and Big Screen application for managing an original Xbox game library and launching games with [Xemu](https://xemu.app/). It keeps its emulator files, settings, and library data separate from other manager installations.

> Xemu X Manager is an independent project and is not affiliated with the official [Xemu project](https://xemu.app/).

## Features

- Install Xemu and check for updates from the game library.
- Add `.iso` and `.xiso` games by file, folder, scanning, or drag and drop.
- Search and sort games, switch between list, grid, and horizontal carousel views, and adjust saved artwork zoom.
- Navigate games with wraparound selection in every library view.
- In the desktop library, show the focused game's back cover when available, fall back to its front cover or a placeholder, and restore the front cover when focus moves away. Big Screen retains its back-cover background.
- Open a dedicated Game Info page for compatibility details, playtime, available front- and back-cover artwork, and rich descriptions from the bundled LizardByte GameDB / IGDB catalog.
- Search and manually match descriptions when automatic matching is ambiguous; saved choices are reused for that game.
- Rename games, open their folders, remove them from the library, or permanently delete a game file with confirmation.
- Start from a Xemu-only Dashboard with recently played games, quick launch, and per-game settings.
- Manage global and per-game Xemu settings using TOML configuration.
- Use a separate fullscreen Big Screen app with controller navigation, shared game details, and global and per-game settings.
- Choose System, Light, Dark, AMOLED, Steam, or OGXBOX appearance in either app.
- Check the installed Xemu version and manually check for the latest version from the About page.

## Contributors and acknowledgments

- Thanks to the contributors to [Xemu-Xenia-Manager](https://github.com/Xemu-Xenia-Manager/xemu-xenia-manager/graphs/contributors), whose work helped shape this Xemu-focused project.
- [Xemu](https://xemu.app/) is the emulator managed by this independent project.
- The bundled game-description catalog is based on [LizardByte GameDB](https://github.com/LizardByte/GameDB), which sources data from [IGDB](https://www.igdb.com/). GameDB is licensed under [AGPL-3.0](https://github.com/LizardByte/GameDB/blob/master/LICENSE); the repository's BSD license does not change upstream data terms.

## Requirements

- Windows
- .NET 10 SDK to build and run from source
- Xemu system files: Boot ROM, BIOS (flash ROM), and HDD image. These files are not included; use files you are legally entitled to use.
- Legally obtained game images in `.iso` or `.xiso` format

## Build and run

Run these commands from the repository root:

```powershell
dotnet build XemuXManager.sln
dotnet run --project source\XemuXManager
```

Run Big Screen directly:

```powershell
dotnet run --project source\XemuXManager.BigScreen
```

Run the test suite:

```powershell
dotnet test XemuXManager.sln
```

Release builds are configured to publish the standalone desktop and Big Screen apps. Existing releases may predate this standalone Xemu app; build the current source using the commands above.

## First-time setup

1. Start the desktop app and choose **Install Xemu** in the library.
2. Open **Xemu Settings** and set the Boot ROM, BIOS, and HDD image paths. Xemu generates its EEPROM automatically on first launch.
3. Add a folder or game image, scan the library if needed, and launch a game. Use **Check for Updates** in the library to check for Xemu updates.

## Settings and saved data

Xemu's global settings and per-game profiles are saved as TOML. Per-game settings inherit global values unless overridden. **Reset To Global** removes that game's overrides.

**Xemu Defaults** restores emulator defaults without deleting game files or library folders. Restoring global defaults clears the Boot ROM, BIOS, and HDD paths, which must be set again before launching; the EEPROM and other non-firmware paths are preserved. Per-game defaults preserve the system-file paths inherited from global settings.

All standalone app data is stored under:

```text
%LOCALAPPDATA%\Xemu-X-Manager\
```

This includes the Xemu installation, configuration, per-game profiles, playtime, artwork, library folders, the desktop window layout, and the standalone app's appearance preference. The Appearance page is available in the desktop navigation and Big Screen menu; both apps use the same saved preference.

## Big Screen controls

The desktop app and Big Screen both open on the Dashboard, which lists up to eight recently played games with playtime and compatibility details. In Big Screen, use **Open Game Library** to browse the full collection. Start Big Screen from the desktop app's **Big Screen** button, or run its project directly.

| Input | Action |
| --- | --- |
| D-pad or arrow keys | Navigate recent games or the library |
| A or Enter | Launch the selected game |
| X | Open per-game settings |
| Start or F2 | Open global settings |
| B or Escape | Return to the library |

The grid-size control is available in Big Screen's global settings.

## Contributing

Feature requests and bug reports can be submitted through the [project issue tracker](https://github.com/Xemu-Xenia-Manager/xemu-xenia-manager/issues). Contributions should include a description of the change and relevant testing.

## Contributors

[![Contributors](https://contrib.rocks/image?repo=Xemu-Xenia-Manager/xemu-xenia-manager)](https://github.com/Xemu-Xenia-Manager/xemu-xenia-manager/graphs/contributors)

## Credits

Thanks to the [Xemu project](https://xemu.app/) and the authors of the libraries used by Xemu X Manager.

## License

This project is licensed under the [BSD-3-Clause License](LICENSE).
