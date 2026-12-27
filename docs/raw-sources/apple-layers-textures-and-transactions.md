- URL: https://developer.apple.com/documentation/quartzcore/catransaction ;
  https://developer.apple.com/documentation/quartzcore/calayer/contents ;
  https://developer.apple.com/documentation/quartzcore/cametallayer ;
  https://developer.apple.com/documentation/quartzcore/cametallayer/presentswithtransaction ;
  https://developer.apple.com/documentation/metal/mtltexture/replace(region:mipmaplevel:withbytes:bytesperrow:) ;
  https://developer.apple.com/documentation/metal/mtlblitcommandencoder ;
  https://developer.apple.com/documentation/metal/preparing-your-metal-app-to-run-in-the-background ;
  https://developer.apple.com/documentation/metal/mtlcommandbuffer/status ;
  https://developer.apple.com/documentation/imageio/kcgimagesourceshouldcache
- Read: 2026-12-26
- Licence: quoted for review, © Apple

Read as the pages' data, in which links have no text: `CGImage`, `true` and `present()` below were filled in where a link stood.

**CATransaction.** "CATransaction is the Core Animation mechanism for batching multiple layer-tree operations into atomic updates to
the render tree. Every modification to a layer tree must be part of a transaction."

**CALayer.contents.** "If you are using the layer to display a static image, you can set this property to the CGImage containing
the image you want to display."

**CAMetalLayer.** It "creates a pool of Metal drawable objects". "The layer reuses a drawable only if it isn't onscreen and there
are no strong references to it."

**presentsWithTransaction.** By default the layer "displays the output of a rendering pass to the display as quickly as possible
and asynchronously to any Core Animation transactions." "Setting this value to true makes the layer draw its contents
synchronously, using whichever Core Animation transaction is current at the time you call the drawable's present() method."

**MTLTexture.replace(region:...).** "This method runs on the CPU and immediately copies the pixel data into the texture. It doesn't
synchronize against any GPU memory operations to the texture."

**MTLBlitCommandEncoder.** Its commands include "Filling buffers with repeating bytes", "Copying data between textures" and "Copying
data between a texture and a buffer".

**Metal in the background.** "If a Metal command queue tries to schedule command buffers after the app moves in the background, the
system prevents those commands from executing." "After your app moves into the background, if Metal sees a new command buffer from
your app, it returns an error, rather than scheduling the command buffer."

**MTLCommandBuffer.status.** The last state is either successful, "which indicates the GPU finished running the command buffer's
commands without any problems", or unsuccessful, "which indicates the GPU stopped running the buffer's commands because of a
runtime issue".

**kCGImageSourceShouldCache.** "A Boolean value that indicates whether to cache the decoded image." The default differs between
32-bit and 64-bit devices.

**Read on 2026-12-27, for step 4 of ADR 0023:** `quartzcore/cametallayer/framebufferonly`, `/nextdrawable()`,
`/allowsnextdrawabletimeout`, `/maximumdrawablecount`, `/drawablesize`, `/presentswithtransaction`, `metal/mtldrawable/present()`,
`metal/mtlstoragemode/shared`, `metal/mtlbuffer/contents()`, `metal/mtlcommandbuffer/addcompletedhandler(_:)` and the
`copy(from:...to:...)` from a buffer to a texture of `metal/mtlblitcommandencoder`, all below `https://developer.apple.com/documentation/`.

**framebufferOnly.** With `true`, the default, "you may not sample, read from, or write to those textures. To support sampling and pixel
read/write operations (at a cost to performance), set this value to `false`." The copy from a buffer needs a texture whose
`isFramebufferOnly` is `false`, and rows whose length in bytes is a multiple of a pixel's.

**nextDrawable().** "If all drawables are in use, the layer waits up to one second for one to become available, after which it returns
`nil`." There are 3 by default. It also returns `nil` "if the layer's `pixelFormat` or other properties are invalid".

**drawableSize.** "The size, in pixels, of textures for rendering layer content."

**presentsWithTransaction, how to.** Commit the command buffer, wait until it is scheduled, then call the drawable's `present()`. Don't use the
command buffer's `present(_:)` with it.

**MTLDrawable.present().** It shows the content "as soon as possible after all scheduled render or write requests for that drawable are
complete".

**MTLStorageMode.shared.** "The CPU and GPU share access to the resource, allocated in system memory." "Ensure that all changes you schedule on
either the CPU or GPU for a resource that uses shared memory complete before accessing that resource on the other processor."

**MTLBuffer.contents().** "A pointer to the shared copy of the buffer data."

**addCompletedHandler.** The driver "calls the completion handlers after the GPU finishes executing the command buffer". It must be added
before `commit()`.

**Not stated there:** whether `nextDrawable()` may be called on another thread than the one that changes the layer's place.

**Not stated on the older pages:** what a new CGImage of a full picture costs when only a small part differs; whether a drawable's
memory is cleared before it is used again or given back; how Image I/O performs with many small pictures.
