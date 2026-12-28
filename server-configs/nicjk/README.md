# NicJK server files

Ready to use without JA_ServerForge as well: copy them into the `base` or `nicjk` folder and start
`nicjkded.x86_64.exe +set fs_game nicjk +set dedicated 2 +set net_port 29071 +exec <file>`.

| Server | Bots | What it is |
|---|---|---|
| `server_nicjk_rots_FFA_bots_rots.cfg` | `bots_rots.cfg` | Fighters by the rules of "Revenge of the Sith" |
| `server_nicjk_rots_swtor_FFA_bots_rots_swtor.cfg` | `bots_rots_swtor.cfg` | Characters on the ROTS animation sets with the SWTOR Force powers, beside ROTS fighters |
| `server_nicjk_basejka_expanded_swtor_FFA_bots_tested.cfg` | `bots_mixed.cfg` (your own) | NicJK's extended Base JKA rules with the SWTOR Force powers |

The files use the ServerForge gameplay settings and their own explicit map rotations. The Expanded
sample keeps its historical filename and runs your local `bots_mixed.cfg`. All three examples share UDP 29071.
Stop one instance before starting another on that port.

The bodies and animations of "Revenge of the Sith" and the effects of The Old Republic are not included. `NicJK_Pack_Builder.bat` in
`nicjk/tools` makes the packs from your own copies of the games;
bots whose files are missing do not join. Fighters under the ROTS rules cannot use the SWTOR Force powers.
