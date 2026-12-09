# P16 reference protocol subsets

The adapters below are opt-in plugin extensions registered by `SimuKit.Reference`. They provide focused examples and byte-level test vectors; they are not claims of complete device or protocol compatibility. A transport and framing choice must still deliver one complete protocol frame per adapter call.

| Extension | Implemented subset | Bounds and exclusions |
|---|---|---|
| `protocol.modbus-rtu` | RTU CRC-16/MODBUS; function 03 read holding registers (1–125) and response; function 06 write one register; exception responses 0x83/0x86 | Caller supplies complete RTU frames; no serial timing, retries, broadcast policy, multi-register write, or functions beyond 03/06. Register addresses are encoded as the zero-based PDU address. |
| `protocol.cctalk` | Standard packet layout and 8-bit additive checksum; ACK header 0, simple-poll header 254, and generic numeric headers | Maximum data length 255; caller supplies complete packet boundaries. No device command database or authentication policy is implied. |
| `protocol.escpos` | Fixed commands `ESC @`, `LF`, `ESC d n`, `GS V 0`, and `GS V 1` | The cut command modes are model-dependent in Epson specifications. This adapter emits bytes only and does not claim every printer supports them; status queries, text encoding, graphics, and other commands are excluded. |

The Modbus vectors follow the [Modbus Application Protocol V1.1b3](https://www.modbus.org/docs/Modbus_Application_Protocol_V1_1b3.pdf) and [Modbus Serial Line Protocol and Implementation Guide V1.02](https://www.modbus.org/file/secure/modbusoverserial.pdf). ccTalk packet/checksum and simple-poll definitions follow [Generic Specification Part 1 v4.7](https://www.elektronika.rs.ba/wp-content/uploads/2025/07/cctalkpart1v4-7.pdf) and [Part 2 v4.7](https://www.elektronika.rs.ba/wp-content/uploads/2025/07/cctalkpart2v4-7.pdf). ESC/POS cut command model variability is described in Epson's [`GS V` reference](https://download4.epson.biz/sec_pubs/pos/reference_en/escpos/gs_cv.html).

Settings schemas are deliberately empty, strict objects because the initial adapters have no per-instance tuning. Full wire framing belongs to a selected framing adapter, and no protocol-specific switch has been added to Engine or the abstractions contracts.
