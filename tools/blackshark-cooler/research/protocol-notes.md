# BRB02 LCD interoperability notes

Verified target: E2B7:7001, firmware 3.0.3. Packet definitions were inspected in the user's installed equipment box, then implemented independently; the official executable/DLL is not bundled with this tool.

HID reports are 65 bytes with report ID zero. Short frames: `A5 length command payload checksum`, where length includes the checksum and checksum is the additive byte sum of the preceding frame bytes.

| Command | Payload / response |
| --- | --- |
| C0 | Screen switch, one byte 0/1; response status zero |
| C1 | Read switch; response one byte 0/1 |
| C2 | Layout: reserved 0, native layout selector 0, field count, repeated field ID/u16 little-endian X/u8 Y; at most three fields |
| 07 | Telemetry: count then repeated field ID/u16 little-endian value |
| C4 | Image metadata: u32 image ID, u32 byte size, u16 CRC-CCITT initial 0, reserved 0; response status zero |
| C5 | Read image metadata; last byte is status |
| C6 | Image upload via long frames; short ACK status zero per packet |
| C7 | Request image readback |
| C8 | Image readback long frames; host sends short ACK status zero |

Field IDs: 0 CPU temperature, 1 GPU temperature, 2 CPU frequency, 3 GPU frequency, 4 native fan RPM, 5 CPU usage, 6 memory usage, 7 clock in minutes since midnight. This tool only sends CPU/GPU temperature and clock; RPM is device-native.

The existing image metadata reports 121552 bytes, exactly `428 * 142 * 2`. Pixels are row-major RGB565, high byte first. The native app's conversion writes RGB565 through a big-endian QDataStream.

Long frames: `A4 length u16_remaining command data checksum`, maximum 58 data bytes. The remaining count includes the current packet; bit 15 is set on the first packet. The final remaining count is 1. The HID report ID byte precedes the frame.

Firmware 3.0.3 returns stale per-frame checksum bytes for some reads, including image readback. Readback checks total size, remaining packet order, and the metadata's whole-image CRC; it does not accept an incomplete image as a backup. Fan heartbeat checksum validation remains enabled.

The confirmed image API stores one RGB565 still image. GIF animation transport or a RAM video-frame API has not been established. No firmware changes, bootloader commands, factory resets, or speculative command sweeps are used.

Upload interoperability: inserting normal cooling/light commands into an active image stream causes firmware 3.0.3 to stop acknowledging image packets. Defer those changes, but let urgent thermal protection abort the upload and take precedence. RPM notifications may pause during upload; valid image ACKs are USB liveness evidence, not RPM measurements. The normal RPM watchdog resumes after a bounded post-upload grace period.

HID input reads remain outstanding across polling timeouts; only shutdown cancels and drains them. The OVERLAPPED structure, report buffer, and count buffer stay alive until completion. Reuse read/write events and avoid an extra controller-loop read delay during transfer. A 2ms gap after each ACK passes current hardware acceptance; zero-gap and flash-boundary-only pacing lose ACKs on this firmware. Keep per-packet confirmation and full image CRC/readback validation.
