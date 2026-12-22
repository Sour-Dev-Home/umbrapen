- URL: https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/direct3ddxgi/desktop-dup-api.md ;
  https://github.com/MicrosoftDocs/sdk-api/tree/docs/sdk-api-src/content (dxgi1_2: nf-dxgi1_2-idxgioutput1-duplicateoutput,
  nf-dxgi1_2-idxgioutputduplication-acquirenextframe, ns-dxgi1_2-dxgi_outdupl_frame_info,
  ns-dxgi1_2-dxgi_outdupl_pointer_position; winuser: nf-winuser-setwindowdisplayaffinity;
  windows.graphics.capture.interop: nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createformonitor) ;
  https://github.com/MicrosoftDocs/winrt-api/tree/docs/windows.graphics.capture (graphicscapturesession_isborderrequired,
  graphicscapturesession_iscursorcaptureenabled, direct3d11captureframepool_createfreethreaded_632756547,
  graphicscaptureitem_trycreatefromdisplayid_707798135) ;
  https://github.com/MicrosoftDocs/windows-dev-docs/blob/docs/hub/apps/develop/media-authoring-processing/screen-capture.md ;
  https://github.com/MicrosoftDocs/SupportArticles-docs/blob/main/support/windows-client/shell-experience/error-when-dda-capable-app-is-against-gpu.md
- Read: 2026-12-22
- Licence: CC-BY-4.0, as GitHub's API reports it for all five repositories. Excerpts, with markup removed
- Commit: win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583 (blob b5b9872f); sdk-api
  656e9656bfaef34dd29cd7ee9e1146aec17e924c (blobs, in the order above: 5f152c4c, 517f6f74, b459349d, 59a9caea, 759f79de,
  fc29035a); winrt-api 5955c185f63ce3305d03189a1c2814d93767b78e (20cf12c1, cb4d3c4c, db85b0c1, 8082b3d8);
  windows-dev-docs b71781ecae073a85f8ed9bc032f6f23e9433e5c6 (8dee2c89); SupportArticles-docs
  e5dcbd10183cab837fcc2cbdf4045ec9b5458f56 (925f8e1e)

## Desktop Duplication (DXGI)

**What it gives.**
- "The desktop duplication API provides remote access to a desktop image for collaboration scenarios. Apps can use the
  desktop duplication API to access frame-by-frame updates to the desktop."
- "The format of the desktop image is always DXGI_FORMAT_B8G8R8A8_UNORM no matter what the current display mode is."
- Dirty regions: "non-overlapping rectangles that indicate the areas of the desktop image that the operating system
  updated since you processed the previous desktop image". Move regions: "rectangles of pixels in the desktop image that
  the operating system moved to another location within the same image".
- "While the operating system accumulates unprocessed desktop image updates, it might run out of space to accurately store
  the update regions. In this situation, the operating system starts to accumulate the updates by coalescing them with
  existing update regions to cover all new updates."

**Rotation.** "You must add explicit code to your desktop duplication client app to support rotated modes. In a rotated
mode, the surface that you receive from IDXGIOutputDuplication::AcquireNextFrame is always in the un-rotated orientation,
and the desktop image is rotated within the surface."

**Pointer.** "Either the mouse pointer is already drawn onto the desktop image that AcquireNextFrame provides or the mouse
pointer is separate from the desktop image." `Visible`: "Specifies whether the hardware cursor is visible."

**DuplicateOutput.**
- "This device must be created from the adapter to which the output is connected."
- "E_ACCESSDENIED if the application does not have access privilege to the current desktop image. For example, only an
  application that runs at LOCAL_SYSTEM can access the secure desktop."
- "DXGI_ERROR_NOT_CURRENTLY_AVAILABLE if DXGI reached the limit on the maximum number of concurrent duplication
  applications (default of four)."
- "DXGI_ERROR_SESSION_DISCONNECTED if DuplicateOutput failed because the session is currently disconnected."
- DXGI_ERROR_UNSUPPORTED: "the application can wait for system notification of desktop switches and mode changes and then
  call DuplicateOutput again after such a notification occurs" (EVENT_SYSTEM_DESKTOPSWITCH, WM_DISPLAYCHANGE).

**AcquireNextFrame.**
- "DXGI_ERROR_ACCESS_LOST if the desktop duplication interface is invalid. The desktop duplication interface typically
  becomes invalid when a different type of image is displayed on the desktop. Examples of this situation are: Desktop
  switch; Mode change; Switch from DWM on, DWM off, or other full-screen application. In this situation, the application
  must release the IDXGIOutputDuplication interface and create a new IDXGIOutputDuplication for the new content."
- "DXGI_ERROR_WAIT_TIMEOUT if the time-out interval elapsed before the next desktop frame was available."
- "You cannot cancel the wait that you specified in the TimeoutInMilliseconds parameter."
- "acquires a new desktop frame when the operating system either updates the desktop bitmap image or changes the shape or
  position of a hardware pointer."

**DXGI_OUTDUPL_FRAME_INFO.**
- LastPresentTime: "The time stamp of the last update of the desktop image. The operating system calls the
  QueryPerformanceCounter function to obtain the value. A zero value indicates that the desktop image was not updated since
  an application last called" AcquireNextFrame.
- AccumulatedFrames: "The number of frames that the operating system accumulated in the desktop image surface since the
  calling application processed the last desktop image."
- ProtectedContentMaskedOut: "Specifies whether the desktop image might contain protected content that was already blacked
  out in the desktop image."

**Two graphics cards** (Microsoft Hybrid; the article "applies to Windows 8.1"): "the DDA does not support being run against
the discrete GPU on a Microsoft Hybrid system. By design, the call fails together with error code DXGI_ERROR_UNSUPPORTED".
Its way out: "run the application on the integrated GPU".

## Windows.Graphics.Capture

- "a yellow notification border is drawn by the system around the actively captured item."
- IsBorderRequired: "Before the system will disable the colored border around the a window or display that is being captured,
  your app must get consent from the user by calling GraphicsCaptureAccess.RequestAccessAsync [...] you must declare the
  graphicsCaptureWithoutBorder capability in your app's package manifest."
- IsCursorCaptureEnabled: "specifying whether the capture session will include the cursor in the captured content."
- CreateFreeThreaded: "Creates a frame pool where the dependency on the DispatcherQueue is removed and the FrameArrived event
  is raised on the frame pool's internal worker thread."
- TryCreateFromDisplayId: needs RequestAccessAsync with Programmatic, and "you must declare the graphicsCaptureProgrammatic
  capability in your app's package manifest".
- CreateForMonitor, the interop function for desktop programs, takes "The monitor handle that represents the monitor to
  capture". Its page names no capability or consent.
- "SystemRelativeTime is QPC (QueryPerformanceCounter) time". "The underlying Direct3D surface is always the size specified
  when creating (or recreating) the Direct3D11CaptureFramePool."
- The folder of the class at that commit has no page for dirty regions (its list holds IncludeSecondaryWindows,
  IsBorderRequired and IsCursorCaptureEnabled among others).

## Keeping a window out of captures (SetWindowDisplayAffinity)

- WDA_EXCLUDEFROMCAPTURE: "The window is displayed only on a monitor. Everywhere else, the window does not appear at all.
  [...] Introduced in Windows 10 Version 2004." WDA_MONITOR: "Everywhere else, the window appears with no content."
- "The window must belong to the current process."
- "protect their own onscreen window content from being captured or copied through a specific set of public operating system
  features and APIs."
- "unlike a security feature or an implementation of Digital Rights Management (DRM), there is no guarantee that using
  SetWindowDisplayAffinity [...] will strictly protect windowed content".

**Not stated on these pages:** whether Desktop Duplication draws a border or shows any sign; whether it leaves out windows of
programs that run as administrator; whether the "specific set" of SetWindowDisplayAffinity includes Desktop Duplication; what
Windows.Graphics.Capture delivers on the lock screen or while an administrator prompt shows; how long after a lock
AcquireNextFrame reports ACCESS_LOST.
