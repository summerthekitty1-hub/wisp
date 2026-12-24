# Wisp

A small, clean web browser for Windows with uBlock Origin Lite built in.

Every push builds a Windows installer: open **Actions**, pick the newest run and download **Wisp-Setup**.

- `src/` the app (C# and WPF, using the WebView2 engine that comes with Windows)
- `pages/app.html` Wisp's own pages, such as settings and history
- `installer/` the installer

uBlock Origin Lite is made by Raymond Hill and contributors (GPL-3.0). Its source is at https://github.com/uBlockOrigin/uBOL-home. The build copies it in unchanged.
