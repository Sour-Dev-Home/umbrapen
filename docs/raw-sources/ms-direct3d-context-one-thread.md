- URL: https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/direct3d11/overviews-direct3d-11-render-multi-thread-intro.md
- Read: 2026-12-26
- Licence: CC-BY-4.0. Excerpts, with markup removed
- Commit: win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583

- "While the use of a device context (ID3D11DeviceContext) is not thread-safe, the use of a Direct3D 11 device (ID3D11Device) is
  thread-safe."
- "Because each ID3D11DeviceContext is single threaded, only one thread can call a ID3D11DeviceContext at a time. If multiple
  threads must access a single ID3D11DeviceContext, they must use some synchronization mechanism, such as critical sections".

**Not stated there:** whether `AcquireNextFrame` uses the device's context while it waits.
