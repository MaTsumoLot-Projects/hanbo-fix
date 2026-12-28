# Razer Hanbo Fix for Synapse 4

Read pump speed, coolant temperature and fan speed directly over USB on Windows. If Synapse shows zeroes while the cooler reports live data, Hanbo Fix can restore sensor polling on one verified Synapse 4 build.

**[Download HanboFix.exe for Windows x64](https://github.com/MaTsumoLot-Projects/hanbo-fix/raw/refs/heads/main/HanboFix.exe)** · [SHA-256](SHA256SUMS.txt) · [Source](HanboFix.cs)

Independent community tool. No affiliation with Razer. The executable is unsigned. Verify its SHA-256 or build it yourself. Keep Windows security protections enabled.

## Check your cooler first

1. Exit Synapse and Chroma from the Razer tray menu. Keep the cooler connected. Run the tool under your normal Windows account.
2. Double-click **HanboFix.exe** and select **1** to request a single USB reading. The program does not install a service or start automatically.
3. Compare it with the Synapse readings. For example, a working pump returned **1,710 RPM** and **32.7 °C** while Synapse displayed zero for both. The fan reported **840 RPM** on one sample and **0 RPM at 0% duty** on another.

A timeout means no matching reply arrived. A zero reading with a nonzero duty, unexpected pump stoppage or rising CPU temperature deserves a hardware check. Stop heavy workloads if cooling is uncertain. This utility cannot repair a stalled pump, wiring or fan power.

## Apply or undo the local fix

Tested with the **Razer Hanbo Chroma 360 mm** (USB 1532:0F35) on Windows 11 x64, .NET Framework 4.8 and Synapse 4.0.896. The USB reader can work independently of the installed Synapse version. Other USB IDs and multiple connected Hanbos are unsupported.

1. Open the Hanbo page once in Synapse so it can cache the device module. Exit all Razer App Engine applications from the tray.
2. Select **2** to check compatibility. Only the exact original module below is eligible.
3. Select **3** to apply the fix. This saves the original under `%LOCALAPPDATA%\HanboFix\original.gz`, verifies it, then replaces one cached file in the current profile.
4. Reopen Synapse, select Hanbo → Performance and allow at least 15 seconds for the readings to update.
5. To undo, exit the Razer applications again and select **4**. Restore requires the matching backup and a recognized patched module.

The patch runs the existing sensor poll every five seconds while the Hanbo system monitor is active, including when its tab is hidden. It does not change cooling curves, fan duty, lighting, drivers or firmware. An update or cache purge may remove it. Check the readings again before reapplying. If the build is unsupported, leave it untouched. Never substitute a cache file from another version.

## Command line

| Command | Action |
| --- | --- |
| `HanboFix.exe --read` | Read the cooler once without Synapse |
| `HanboFix.exe --status` | Inspect the local Synapse cache |
| `HanboFix.exe --apply` | Back up and apply the supported fix |
| `HanboFix.exe --restore` | Restore the saved original |
| `HanboFix.exe --self-test` | Test sample reports without hardware |

Exit codes are 0 for success, 1 for an error and 2 for invalid usage. If another program is polling the same device, exit it before trying the standalone reader again.

## What went wrong

In the tested build, the UI sends a HANBO request to start a timer called `getSpeedOfFanAndPumpTimer`. The timer exists but the dispatch switch omits HANBO. The fix pairs the timer with the Hanbo-specific start and stop calls for `rzSystemMon`. No Razer code or cached module is distributed.

The tool checks the original compressed file by SHA-256, verifies the modified JavaScript, and preserves the cache entry length using a gzip comment. It removes the obsolete source map reference. If compression cannot fit or verification fails, the tool refuses the change.

- Module: `6259.584850d2dc47de40211b.js`
- Original gzip SHA-256: `1fbaadc969eada43e7c07afa7df32692287479a76888d461505ff5e08eafd43a`
- Cache directory: `%LOCALAPPDATA%\Razer\RazerAppEngine\User Data\Default\Cache\Cache_Data`

## Build and verification

Run `.\build.ps1` from Windows PowerShell in the source directory. The script uses the 64-bit .NET Framework compiler, runs decoder tests and prints the executable hash. To verify the downloaded binary, compare `Get-FileHash .\HanboFix.exe -Algorithm SHA256` with SHA256SUMS.txt from the same revision.

The standalone reader was tested on a physical Hanbo. Apply, repeat apply, restore, repeat restore and unknown-file rejection were tested with an isolated cache copy. The polling change was verified in Synapse after restarting the application. Persistence across Windows restarts and future Razer updates is unverified.
