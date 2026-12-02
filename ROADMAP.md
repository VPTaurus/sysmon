# SysMon roadmap

## Next: widget control panel (planned for the home PC)

A small row / grid of quick-action buttons in the widget (collapsible, user picks which buttons and their order).

- [ ] **Power timer** – shut down / restart / sleep in 15 min, 30 min, 1 h, 2 h or at a set time, with a countdown
      in the widget and a one-click cancel (`shutdown /s /t N`, `shutdown /a`; sleep via SetSuspendState).
- [ ] **Lights off (RGB / LEDs)** – depends on the home PC's hardware. Most universal route: **OpenRGB** (free, supports
      most motherboards, RAM, GPUs, keyboards, mice) with its SDK server enabled; SysMon sends "all off" / restores a
      profile. Vendor alternatives if OpenRGB doesn't cover a device: Corsair iCUE SDK, Razer Chroma SDK, Logitech LED SDK,
      ASUS Aura. Laptop keyboard backlight is vendor-specific. *Check the home PC's devices first.*
- [ ] Instant actions: lock, sleep, monitor off, restart.
- [ ] Sound: mute / unmute, volume, switch output device (speakers / headset).
- [ ] Display: night light / dark mode toggle, brightness (laptops).
- [ ] Focus: Do Not Disturb on/off, keep awake (already exists, move into the panel).
- [ ] Network: Wi-Fi / Bluetooth on/off (Windows radio API, no admin).
- [ ] Quick launch: user-defined buttons for apps, folders, websites or scripts.
- [ ] Optional hotkey per button; same buttons available from the tray menu.

## Backlog

- [ ] Clock in the taskbar readout (Windows already shows one there, so skipped for now)
- [ ] Per-monitor DPI awareness – skipped for now: all 3 monitors run at 100 %, so it changes nothing visible.
      Worth doing when screens with different scaling are used together (e.g. laptop display at 150 % + 100 % monitors).
- [ ] Code signing (avoids the SmartScreen "unknown publisher" warning for downloads)
- [ ] Explanations for common processes (MsMpEng = Defender scan, ...) in alerts, process table and reports
- [ ] Not possible without admin rights: CPU temperature (non-NVIDIA), fan speeds, per-app network usage, power draw

## Done

- Floating widget (CPU/cores, RAM, GPU, disk I/O, storage, network, ping, connection, data usage, top processes, battery), themes, layouts, alerts, settings
- Fullscreen dashboard with ranges, charts, stats, processes, anomalies, CSV export
- Statistics logging (CSV per day + process log + anomaly log, retention)
- Anomaly detection (learned baselines + rules) and self-test (16/16 scenarios)
- Click anomaly → zoom charts + processes at that time
- Taskbar readout
- Global hotkeys (Ctrl+Alt+M / W / C / K)
- Git repository, README
- Expandable dashboard graphs (button or double-click, min/avg/max of the window, Esc to go back)
- Utilities: keep PC awake (SetThreadExecutionState, timed or indefinite, optional screen on), opt-in presence mouse nudge within a time window after N idle minutes
- Clock (time, optional seconds and date) in widget, Mini layout and dashboard
- Start view setting (widget / taskbar / dashboard / tray / last)
- GitHub Actions: build + self-test on every push, release with SysMon.exe on `v*` tags; version stamping
- Memory: WPF software rendering (~300 MB / 70 threads -> ~90 MB / 28 threads); PDH counters measured at < 7 MB
- Process history view: click a process in the dashboard to chart its CPU and memory (2 s in memory, per-minute log)
- 5-minute daily summary files: 30-day dashboard view loads in ~60-100 ms (tested with 30 days / 230k synthetic rows)
- Daily report: morning notification + report window (cards, CPU by hour, top processes, anomalies, day navigation)
- Update check against GitHub releases + one-click self-update (verified: 1.0.0-dev -> 1.0.0 download, swap, restart)
- Process actions: right-click a process for history, file location, web search, copy name, end process (protected list)
- Compare periods: overlay previous period / same time yesterday / last week as dashed lines, card deltas
- Per-user install / uninstall: Settings > Apps entry, Start Menu, install offer for downloaded copies, clean uninstall
- Keep awake until a set time (tray one-click "Until 17:30", time dialog, Settings; earlier time = tomorrow)
- Widget hides while the dashboard is open (back on close / minimise / Esc / "Widget" button)
- New readings: CPU clock, disk latency, per-app disk I/O, memory commit, battery health; disk-latency anomaly rule (self-test 17/17)
- Health & cleanup page: score + 11 checks with explanations and actions; confirmed temp cleanup / Recycle Bin
- Standby markers: Modern Standby / sleep periods as grey bands on charts, in status line and daily report
  (option "keep monitoring while plugged in" deliberately not added)
- Day summary tab replaces the separate daily report window: verdict sentence, 24-hour day ribbon, two-week day strip,
  comparison with a usual day, top apps, anomaly + standby timeline; click-through to the Live view
- Settings tab replaces the settings window: section list, themed switches / pills / drop-downs, widget kept visible
  while it's open; build.ps1 `-OutDir` to build while the dist copy is running
