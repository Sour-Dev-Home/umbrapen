- URL: https://developer.apple.com/tutorials/data/documentation/network/nwconnection/datatransferreport/pathreport.json
- Read: 2026-12-26
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

`NWConnection.DataTransferReport.PathReport`, iOS and iPadOS 13.0 and later: "A report that contains details about data transfer
over a single network path." Among its values:

| Value | Apple's description |
|---|---|
| `retransmittedTransportByteCount` (`UInt64`) | "The number of bytes the transport protocol retransmitted." |
| `sentTransportByteCount` (`UInt64`) | "The number of bytes sent into the transport protocol." |
| `transportSmoothedRTT` | "The smoothed round-trip time the transport protocol measured." |
| `transportMinimumRTT` | "The minimum round-trip time the transport protocol measured." |

A report begins with `NWConnection.startDataTransferReport()`: "Begins a new data transfer report, which can later be collected."

The page doesn't say whether `sentTransportByteCount` holds the bytes that were sent again.
