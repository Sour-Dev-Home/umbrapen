- URL: https://learn.microsoft.com/en-us/windows/win32/direct3d11/overviews-direct3d-11-render-multi-thread-intro (updated 2025-03-11)
  and https://learn.microsoft.com/en-us/windows/win32/api/d3d11_4/nf-d3d11_4-id3d11multithread-setmultithreadprotected (updated 2025-08-15)
- Read: 2026-12-27
- Licence: CC-BY-4.0. Excerpts, with markup removed

**Introduction to Multithreading in Direct3D 11.**
- "While the use of a device context (ID3D11DeviceContext) is not thread-safe, the use of a Direct3D 11 device (ID3D11Device) is
  thread-safe. Because each ID3D11DeviceContext is single threaded, only one thread can call a ID3D11DeviceContext at a time."
- "Only one thread at a time should use the immediate context. However, your application should also use that same thread for
  Microsoft DirectX Graphics Infrastructure (DXGI) operations".
- "It is invalid to use an immediate context concurrently with most of the DXGI interface functions. For the March 2009 and later
  DirectX SDKs, the only DXGI functions that are safe are AddRef, Release, and QueryInterface."

**So** the context may not be used while another thread is in `AcquireNextFrame` or `ReleaseFrame`: both are DXGI functions, and neither
is one of the three.

**ID3D11Multithread::SetMultithreadProtected.** "Turns multithread protection on or off." The page doesn't mention DXGI, so it is no
evidence that this lock covers DXGI's functions.

What `ReleaseFrame` does to the picture is in [the capture's source](ms-desktop-duplication-and-direct3d-copies.md).
