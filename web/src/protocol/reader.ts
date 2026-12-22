/** Reads little-endian fields. Past the end it returns zeros and sets `truncated`; it never throws. */
export class Reader {
  truncated = false;
  private offset = 0;
  private readonly view: DataView;

  constructor(private readonly source: Uint8Array) {
    this.view = new DataView(source.buffer, source.byteOffset, source.byteLength);
  }

  get remaining(): number {
    return this.source.length - this.offset;
  }

  u8(): number {
    const at = this.take(1);
    return at === undefined ? 0 : this.view.getUint8(at);
  }

  u16(): number {
    const at = this.take(2);
    return at === undefined ? 0 : this.view.getUint16(at, true);
  }

  u32(): number {
    const at = this.take(4);
    return at === undefined ? 0 : this.view.getUint32(at, true);
  }

  i32(): number {
    return this.u32() | 0;
  }

  u64(): bigint {
    const at = this.take(8);
    return at === undefined ? 0n : this.view.getBigUint64(at, true);
  }

  f32(): number {
    const at = this.take(4);
    return at === undefined ? 0 : this.view.getFloat32(at, true);
  }

  /** A copy of the next `count` bytes, or none when fewer are left. */
  bytes(count: number): Uint8Array {
    const at = this.take(count);
    return at === undefined ? new Uint8Array(0) : new Uint8Array(this.source.subarray(at, at + count));
  }

  /** Where the next field starts, or undefined when it doesn't fit. */
  private take(count: number): number | undefined {
    const at = this.offset;
    if (count > this.remaining) {
      this.truncated = true;
      this.offset = this.source.length;
      return undefined;
    }
    this.offset += count;
    return at;
  }
}
