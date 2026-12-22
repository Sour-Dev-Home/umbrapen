// spec-v0 §3: every encoder writes NaN as 00 00 C0 7F. setFloat32 may write other NaN bits.
const WIRE_NAN = 0x7fc00000;

/** Writes little-endian fields into a message of a known size. */
export class Writer {
  readonly result: Uint8Array;
  private offset = 0;
  private readonly view: DataView;

  constructor(length: number) {
    this.result = new Uint8Array(length);
    this.view = new DataView(this.result.buffer);
  }

  u8(value: number): void {
    this.view.setUint8(this.offset, value);
    this.offset += 1;
  }

  u16(value: number): void {
    this.view.setUint16(this.offset, value, true);
    this.offset += 2;
  }

  u32(value: number): void {
    this.view.setUint32(this.offset, value, true);
    this.offset += 4;
  }

  i32(value: number): void {
    this.u32(value >>> 0);
  }

  u64(value: bigint): void {
    this.view.setBigUint64(this.offset, value, true);
    this.offset += 8;
  }

  f32(value: number): void {
    if (Number.isNaN(value)) return this.u32(WIRE_NAN);
    this.view.setFloat32(this.offset, value, true);
    this.offset += 4;
  }

  bytes(value: Uint8Array): void {
    this.result.set(value, this.offset);
    this.offset += value.length;
  }
}
