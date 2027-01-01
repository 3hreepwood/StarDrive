# Admirals: officer names and portraits (for modders)

With the **Admirals** game rule on, every empire's fleets are led by named admirals, trained as cadets first.
A mod gives each race its own officer names and faces with two kinds of files.

## Names

`NameGenerators/officernames_<ShipType>.txt`, in the mod (or the game), one file per race, named after the race's
`ShipType` (for example `officernames_fed.txt`, `officernames_Klingon.txt`).

- Names are separated by commas, as the spy names are, or written one per line. Each name is used once.
- A new admiral or cadet takes a name from the list that no living officer of its empire has, a name with a portrait
  first, picked at random. Only when every name is in use does the game invent one (from the race's officer or spy
  names file, as before).
- Spies keep their own names (`spynames_<ShipType>.txt`).

## Portraits

`Textures/Officers/Portraits/<ShipType>/<Name>.png` (PNG, as the game's other textures), in the mod's `Textures` folder
(or the game's), the file named exactly as the officer: `Textures/Officers/Portraits/fed/Picard.png`. Only a `.png`
counts as the officer's picture.

- They are ordinary textures: the game's normal Textures lookup finds them (the mod's file over the game's), packs each
  race's folder into one texture the first time a face of that race is needed, and keeps it. A short pause the first
  time a race's faces are shown, once; the packed copy is reused after that.
- An officer whose name has no picture shows its race's leader portrait (`Textures/Portraits/<PortraitName>`, the one
  on the diplomacy screen). Only if that is missing too does an empty box show.
- Portraits are drawn fitted into their box, keeping their shape; the small square spots show the picture's top
  square, where the head is, so keep the face in the top part of the picture. 128x160 (about 4:5) suits every spot.

Where the faces show, in pixels at 1920x1080 and UI scale 1:

| Where | Size |
|---|---|
| Officers screen and the rank-up popup | 100 x 120 |
| Promotion popup (a cadet made admiral) | 100 x 120 |
| Fleet screen, Officers list rows | 32 x 32, head |
| Fleet screen, Fleet Hotkeys buttons while Officers is on | 36 x 36, head |
| Enemy admiral line above the ship panel, when spies know the name | 18 x 18, head |

The ring around an admiral's flagship (the player's fleets only) shows "Adm. Name (rank N)" and one small star per rank,
no portrait.
