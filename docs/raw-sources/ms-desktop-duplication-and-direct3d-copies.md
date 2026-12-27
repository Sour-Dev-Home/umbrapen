- URL: https://github.com/MicrosoftDocs/sdk-api/tree/docs/sdk-api-src/content (dxgi1_2: nf-dxgi1_2-idxgioutput1-duplicateoutput,
  nf-dxgi1_2-idxgioutputduplication-acquirenextframe, nf-dxgi1_2-idxgioutputduplication-releaseframe,
  ns-dxgi1_2-dxgi_outdupl_frame_info; dxgi: ns-dxgi-dxgi_output_desc, nf-dxgi-idxgiadapter-enumoutputs; d3d11:
  nf-d3d11-id3d11devicecontext-copysubresourceregion, nf-d3d11-id3d11devicecontext-map,
  ns-d3d11-d3d11_mapped_subresource) ;
  https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/direct3ddxgi/dxgi-error.md
- Read: 2026-12-23
- Licence: CC-BY-4.0, as recorded for both repositories in `ms-screen-capture-apis.md`. Excerpts, with markup removed
- Commit: sdk-api 656e9656bfaef34dd29cd7ee9e1146aec17e924c (blobs, in the order above: 5f152c4c, 517f6f74, 9aa4fb1f, b459349d,
  5aa89316, 8e2221c9, b73e4f01, ebc705cc, f5974ded); win32 bc82a65f74ef2c4f2f44a3d7db5f7cfebfdc3583 (8d0e29c4)

What `ms-screen-capture-apis.md` has already isn't repeated here.

## Taking and giving back a picture of the desktop

**AcquireNextFrame.**
- "DXGI_ERROR_INVALID_CALL if the application called AcquireNextFrame without releasing the previous frame."
- "Possibly other error codes that are described in the DXGI_ERROR topic."
- "The new frame that AcquireNextFrame acquires might have only the desktop image updated, only the pointer shape or position
  updated, or both."

**ReleaseFrame.**
- It returns "DXGI_ERROR_ACCESS_LOST if the desktop duplication interface is invalid", with the same examples as
  AcquireNextFrame.
- "The application must release the frame before it acquires the next frame. After the frame is released, the surface that
  contains the desktop bitmap becomes invalid; you will not be able to use the surface in a DirectX graphics operation."
- "For performance reasons, we recommend that you release the frame just before you call the [...] AcquireNextFrame method to
  acquire the next frame. When the client does not own the frame, the operating system copies all desktop updates to the
  surface. This can result in wasted GPU cycles if the operating system updates the same region for each frame that occurs."

**DXGI_OUTDUPL_FRAME_INFO.**
- "If only the pointer was updated (that is, the desktop image was not updated), the AccumulatedFrames,
  TotalMetadataBufferSize, and LastPresentTime members are set to zero."
- ProtectedContentMaskedOut: "TRUE if protected content was already blacked; otherwise, FALSE. The application can use this
  information to notify the remote user that some of the desktop content might be protected and therefore not visible."

**GetFrameDirtyRects and GetFrameMoveRects** (read 2026-12-26 at
https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_2/nf-dxgi1_2-idxgioutputduplication-getframedirtyrects and
.../nf-dxgi1_2-idxgioutputduplication-getframemoverects, both "updated 2024-02-22").
- "Gets information about dirty rectangles for the current desktop frame."
- The size required: "the number of bytes that GetFrameDirtyRects needs to store information about dirty regions". The caller
  can use it "to determine the number of RECTs returned".
- "DXGI_ERROR_MORE_DATA if the buffer that the calling application provided was not big enough."
- "DXGI_ERROR_INVALID_CALL if the application called GetFrameDirtyRects without owning the desktop image."

**Areas that hold more than changed** (read 2026-12-26 at
https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_2/ns-dxgi1_2-dxgi_outdupl_frame_info, "updated 2024-02-22", and
https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/desktop-dup-api, "updated 2025-04-15").
- RectsCoalesced: "Specifies whether the operating system accumulated updates by coalescing dirty regions. Therefore, the dirty
  regions might contain unmodified pixels."
- AccumulatedFrames: "If the AccumulatedFrames value is greater than one, more desktop image updates have occurred while the
  application processed the last desktop update."
- Dirty regions "are non-overlapping rectangles that indicate the areas of the desktop image that the operating system updated
  since you processed the previous desktop image."
- "While the operating system accumulates unprocessed desktop image updates, it might run out of space to accurately store the
  update regions. In this situation, the operating system starts to accumulate the updates by coalescing them with existing
  update regions to cover all new updates."
- Not stated: whether a program that draws through the graphics card, as a canvas may, reports only what it changed, and
  whether a moved area can overlap a dirty one.

**DuplicateOutput.** The device: "This device must be created from the adapter to which the output is connected."

## Errors (DXGI_ERROR)

| Name | Value | Meaning, as quoted |
|---|---|---|
| DXGI_ERROR_ACCESS_LOST | 0x887A0026 | "The desktop duplication interface is invalid." |
| DXGI_ERROR_WAIT_TIMEOUT | 0x887A0027 | "The time-out interval elapsed before the next desktop frame was available." |
| DXGI_ERROR_DEVICE_REMOVED | 0x887A0005 | "The video card has been physically removed from the system, or a driver upgrade for the video card has occurred." |
| DXGI_ERROR_DEVICE_HUNG | 0x887A0006 | "The application's device failed due to badly formed commands sent by the application." |
| DXGI_ERROR_DEVICE_RESET | 0x887A0007 | "The device failed due to a badly formed command." |
| DXGI_ERROR_INVALID_CALL | 0x887A0001 | "The application provided invalid parameter data" |

## Which monitor

- DXGI_OUTPUT_DESC, DeviceName: "A string that contains the name of the output device." DesktopCoordinates: "the bounds of
  the output in desktop coordinates. Desktop coordinates depend on the dots per inch (DPI) of the desktop."
  AttachedToDesktop: "True if the output is attached to the desktop; otherwise, false."
- EnumOutputs: "If the adapter came from a device created using D3D_DRIVER_TYPE_WARP, then the adapter has no outputs, so
  DXGI_ERROR_NOT_FOUND is returned." (So the software device of the tests can't reach a screen.)

## Copying a part of a texture

**CopySubresourceRegion.**
- pSrcBox: "defines the source subresource that can be copied. [...] The box must fit within the source resource."
- "If you try and copy outside the destination resource or specify a source box that is larger than the source resource, the
  behavior of CopySubresourceRegion is undefined."
- It "is an asynchronous call, which may be added to the command-buffer queue".

**Map.** "Gets a pointer to the data contained in a subresource, and denies the GPU access to that subresource." It "also
returns DXGI_ERROR_DEVICE_REMOVED if MapType allows any CPU read access and the video card has been removed."

**D3D11_MAPPED_SUBRESOURCE,** RowPitch: "The runtime might assign values to RowPitch and DepthPitch that are larger than
anticipated because there might be padding between rows and depth."

## From the headers of the Windows SDK 10.0.26100.0 (read on the PC, not quoted)

Places of the functions in the interfaces' tables, counted from 0 in the C declarations:

| Interface | Header | Functions |
|---|---|---|
| ID3D11Device | um/d3d11.h | CreateTexture2D 5 |
| ID3D11DeviceContext | um/d3d11.h | Map 14, Unmap 15, CopySubresourceRegion 46 |
| ID3D11Texture2D | um/d3d11.h | GetDesc 10 |
| IDXGIFactory1 | shared/dxgi.h | EnumAdapters1 12 |
| IDXGIAdapter | shared/dxgi.h | EnumOutputs 7 |
| IDXGIOutput | shared/dxgi.h | GetDesc 7 |
| IDXGIOutput1 | shared/dxgi1_2.h | DuplicateOutput 22 |
| IDXGIOutputDuplication | shared/dxgi1_2.h | AcquireNextFrame 8, GetFrameDirtyRects 9, GetFrameMoveRects 10, ReleaseFrame 14 |

**Not stated on these pages:** which windows set ProtectedContentMaskedOut, and whether one with WDA_EXCLUDEFROMCAPTURE does;
whether the first frame holds the whole desktop; whether DeviceName is the same name that GetMonitorInfo gives; whether
memory for textures is cleared before another program gets it.
