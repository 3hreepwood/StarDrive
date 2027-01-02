# Admirals

With the **Admirals** game rule on, every empire's fleets are led by named admirals, trained as cadets first.
A mod gives each race its own officer names and faces with two kinds of files, described after how the rule works.


## How it works

The Admirals rule (EnableOfficers in Globals.yaml sets whether it starts ticked) gives every major empire named admirals who lead its fleets, and cadets trained at its capital who serve aboard until they become admirals. The player and the AI follow the same rules. Pirates, minor factions, the Remnant and rebels have no officers. Every number below is a setting in `Content/Officers/OfficerSettings.yaml`, which a mod can override line by line.

### Who leads which fleet
- A fleet can have an admiral when it has a warship; for the AI, only a fleet it keeps together between tasks (a kept fleet).
- Fleets are ranked by importance: a fleet on a task first, then the stronger. The best free admirals go to the most important fleets without one.
- A free admiral at least one rank above a fleet's admiral takes the fleet once that admiral has led it AdmiralSwapCooldownTurns. Two seated admirals trade places the same way, so the higher rank leads the more important fleet.
- A fleet with no admiral takes the admiral of a clearly less important fleet (by AdmiralMoveImportanceMargin) at once.
- The player can assign an admiral, lock it to its fleet (never moved automatically), or hold it in the pool (given no fleet).
- After a fleet changes, the admirals are given out again at most once a second of game time, and at once when a flagship is lost or an away admiral is back.
- An empire may have one admiral per fleet it can have (the player's fleet keys, the AI's kept fleets). An admiral an event brings joins even past the limit; the limit only holds back cadet promotions until there is room.

### Flagships and flanks
- The admiral is aboard the flagship: the fleet's largest warship, unless the player chose another on the fleet screen. The choice ends when that ship dies, is captured, or leaves the fleet.
- In combat the admiral stays aboard its ship even if the fleet picks another to lead; out of combat it moves to the flagship.
- The perks reach the flagship's flank and every flank with a cadet aboard; the movement perks reach the whole fleet. Each admiral rank also makes all the fleet's ships earn experience faster (AdmiralXpBonusPerRank).

### Ranks, experience and perks
- Ranks and the experience for each are in `Officers/AdmiralRanks.xml`, with caps on the rare top ranks. Admirals gain experience from their fleets' kills (AdmiralKillXpShare) and from leaving a battle of at least 10 seconds (AdmiralBattleXp, more when defending one of the empire's planets).
- At each rank the admiral chooses a perk of `Officers/AdmiralPerks.xml` (two at the last TwoPerkRanks ranks). The AI picks at once by its temperament and the fleet's role; the player has PerkAutoPickTurns, then the same rule picks.
- When more admirals hold a capped rank than it allows (an empire joined, or the rank list got shorter), the least experienced step down a rank at a time to the highest rank with room, keeping their experience and perks.

### Cadets
- The capital trains a cadet every CadetTrainingTurns (faster with the techs' and buildings' Cadet Training Bonus) while fewer than MaxCadetsInPool wait in the pool. Cadets are placed one per flank, aboard its largest ship.
- A cadet gains experience from its flank's kills and battles (faster with Cadet Experience Bonus); both bonuses are worked out once a turn. Its ranks are in `Officers/CadetRanks.xml`, and at PromotionXp it becomes a first-rank admiral when there is room.
- A cadet learns each perk its admiral picks as a trait (TraitStrength of the perk, at most MaxTraits), which works once it is an admiral.
- A cadet whose ship is destroyed, left a derelict or captured is lost (CadetLossChance) or goes back to the cadet pool. Captured cadets are never held prisoner.

### Lost flagships and prisoners
- A flagship destroyed, left tumbling or a derelict, or captured by pirates, the Remnant or rebels: the admiral is injured and away AdmiralLostTurns (60 turns, about 5 minutes at normal speed).
- Captured by a major empire: the admiral is its prisoner for PrisonerTurns (240 turns, about 20 minutes), unless it escapes (PrisonerEscapeChance a turn) or the captor is defeated.
- All prisoners between two empires go home when they make peace or when one joins the other (a surrender or a federation), with no trust for it.
- On the diplomacy screen prisoners can be traded for anything the screen trades, or added as a sweetener. They are worth PrisonerTradeValue plus PrisonerTradeValuePerRank a rank, one's own back PrisonerOwnValueMultiplier times more, and a prisoner returned earns at most PrisonerGiftTrustCap trust.
- The AI adds the prisoners it holds to its own peace and treaty offers, and asks back its own: always with peace, and with a treaty only as far as the prisoners it returns pay for them.

### Service record, nicknames and intel
- Each officer keeps a service record of its latest events, saved as text ids with their arguments and shown in the player's language.
- A big win earns an admiral a nickname from the battle's system (NicknameWinRatio, NicknameOutnumberedRatio, NicknameMinLoss).
- What the player learns of an enemy admiral depends on its spies: with infiltration, the name from AdmiralIntelNameLevel and the perks from AdmiralIntelPerksLevel; with the legacy spies, from AdmiralIntelNameMoles and AdmiralIntelPerksMoles moles. An ally's admirals are always known. The enemy ship's admiral whose fleet took an admiral's flagship becomes that admiral's nemesis.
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
