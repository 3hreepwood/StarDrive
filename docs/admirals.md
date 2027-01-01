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

## Officers as event rewards

An exploration event's outcome (a file in `Exploration Events`) can bring an admiral or a cadet into the service of the
empire that triggered it, the player or the AI alike, with a `<GrantOfficer>` block beside the outcome's other rewards:

```xml
<Outcome>
  <Chance>100</Chance>
  <TitleText>An Escape Pod</TitleText>
  <DescriptionText>Inside the pod, barely alive, is {Officer}, a veteran captain lost for years.</DescriptionText>
  <GrantOfficer>
    <Type>Admiral</Type>          <!-- Admiral (the default) or Cadet -->
    <Name>Garth</Name>            <!-- leave out for a name from the race's officer names list -->
    <Rank>3</Rank>                <!-- its admiral rank, or its cadet rank for a cadet; left out: the first -->
    <Temperament>Bold</Temperament> <!-- Bold, Cautious or Methodical; left out: drawn as usual -->
    <Traits>                      <!-- perk ids of Officers/AdmiralPerks.xml it knows as traits (at TraitStrength, 25%) -->
      <string>FocusedFire</string>
      <string>HoldTheLine</string>
    </Traits>
    <Race>fed</Race>              <!-- another race's ShipType, for an officer of that race; left out: the empire's own -->
  </GrantOfficer>
</Outcome>
```

- Every part but the block itself is optional. An unknown perk id is left out; a rank above the last is the last, and a
  rare top rank already at its cap (Officers/AdmiralRanks.xml) gives the highest rank with room.
- An admiral joins the empire's pool with its rank's experience, and a cadet its cadet pool. An admiral joins even when
  the empire is at its admiral limit: it waits in the pool, and the limit only holds back the empire's cadets'
  promotions until there is room again. A cadet joins however many cadets are waiting.
- `Race`: the officer's name comes from that race's officer names list, and its portrait from that race's folder
  (`Textures/Officers/Portraits/<Race>/`), or that race's leader portrait; it keeps its race when a cadet is promoted.
- `{Officer}` in the outcome's `DescriptionText` is replaced by the officer's name in the event window, which also says
  "Adm. <name> has joined your service." (or "Cadet ..."). The player gets the same as a notification, and the
  officer's service record starts with "Joined from <the outcome's title>".
- Only with the Admirals rule on. With it off the block does nothing, and the rest of the outcome still happens.
