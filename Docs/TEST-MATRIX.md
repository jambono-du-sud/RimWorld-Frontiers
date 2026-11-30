# Multiplayer validation matrix

## Automated checks (CI)

| Area | Scenario | Expected result |
|---|---|---|
| Transport | Two clients connect at once | Host observes both peers and remote endpoints |
| Transport | Client sends payload | Host receives exact UTF-8 payload |
| Transport | Host sends private payload | Only selected client receives it |
| Transport | Host broadcasts | Both clients receive the payload |
| Transport | Client disconnects | Host observes the matching peer ID |
| Transport | Host closes a selected peer | Only that peer is disconnected |
| Discovery | Two local listeners | Second listener receives multicast lobby beacon |
| Transport | Client reconnects | New connection is accepted |
| Content | About and Defs XML | Every XML file parses |
| Build | RimWorld 1.6 assembly | Assemblies/RimWorldFrontiers.dll exists |
| Package | Installable ZIP | About, Defs and Assemblies are included |

## Manual two-instance RimWorld 1.6 checks

Run two separate game processes on the same LAN. Use identical game, DLC and mod
versions. Keep the player logs from both processes.

| ID | Scenario | Expected result | Status |
|---|---|---|---|
| GAME-01 | Host creates a session; second player joins | Both show the same session and roster; host monitor shows TCP accept then authenticated player identity | Not tested |
| GAME-02 | Different world seed or mod load order | Host rejects incompatible client with a useful message | Not tested |
| GAME-03 | Save and reload with both players | Player IDs, colony identities and session state recover | Not tested |
| GAME-04 | Client disconnects unexpectedly | Session pauses and remaining player sees wait/leave prompt | Not tested |
| GAME-05 | Client reconnects before timeout | Session resumes without duplicate roster entries | Not tested |
| GAME-06 | Caravan reaches another player's settlement | Exactly one invitation appears for that visit | Not tested |
| GAME-07 | Recipient refuses invitation | Owner receives refusal feedback | Not tested |
| GAME-08 | Recipient accepts invitation | Both clients open the trade window | Not tested |
| GAME-09 | Gift/transfer is accepted | Items arrive once; sender escrow is cleared | Not tested |
| GAME-10 | Transfer is refused or target disconnects | Escrow is rolled back; no item duplication | Not tested |
| GAME-11 | Two clients save/load around pending transfer | No duplicated or lost items | Not tested |

## Test report template

Record:
- Build tag or commit SHA:
- RimWorld version and platform:
- Host/client OS:
- DLC and active mod list/load order:
- Scenario ID:
- Result and exact reproduction steps:
- Relevant Player.log excerpts from both instances:
- Save files available (remove personal data before sharing):
