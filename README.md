# Party Icons Evolved

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FINAL FANTASY XIV that customises the nameplates above
your party members: job icon, raid role indicator, and a name as short as you want it.

Everything is drawn by the game's own nameplate UI rather than as an overlay on top of it. The text uses the game
font and the game's boxed letters, the job icon is a native image node inside the nameplate, and both are scaled,
depth-sorted, faded and hidden by the game exactly like the rest of the nameplate. Players who are not in your
party are never touched.

## Features

**Name**

- Show or hide the name.
- Limit it to a maximum number of characters. This is applied on top of the game's own setting, so the name is
  first abbreviated the way you chose under *Character Configuration → Display Name Settings → Display Type*
  (Full Name, Surname Abbreviated, Forename Abbreviated, Initials) and then cut to your limit.
- Colour: the game's default, the colour of the player's role, or a colour of your choice.
- Optionally hide the title and the Free Company tag, and scale the whole nameplate.

**Job icon**

- Four styles: framed (as on the party list), embossed, glowing, or tinted by role.
- Position: left, right, above or below the name, with fine-tuning offsets.
- Size from 0.25x to 4x.

**Role indicator**

- `MT` `OT` `H1` `H2` `M1` `M2` `R1` `R2`, as used in raid plans, with up to six of each role for alliances and
  odd parties: `H1`–`H6`, `M1`–`M6`, `R1`–`R6`. With a third tank, tanks read `T1`–`T6` instead of `MT`/`OT`.
- Or Eastern labels: `MT` `ST` `H1`–`H6`, and `D1`–`D7` shared by all DPS (melee first, then physical ranged,
  then magic ranged).
- Shown before or after the name, as boxed letters or plain text.
- Its own size (0.25x to 4x) and fine-tuning offsets, independent of the name.
- A colour per role (tank, healer, melee, ranged). The defaults are the same game UI colours xivPartyIcons uses.

**Role assignment**

- *Automatic*: from each member's job and their place on the party list. Some jobs go first (can be turned off):
  Warrior is MT, regen healers (White Mage, Astrologian) are H1 before shield healers (Scholar, Sage), and
  physical ranged (Bard, Machinist, Dancer) come before magic ranged. Melee, and players of the same kind, keep
  party list order. A job only takes slots of its own role.
- *Party chat*: a party member who sends a message that contains only a role, e.g. `M1`, gets that role. A role
  of a different kind (a Summoner asking for `MT`) is not applied; you get a notification instead, and once the
  player's role is changed by hand (*Change Role*) their requests for the new role are accepted.
- *Right-click*: right-click a party member (in the world or on the party list) → **Role Indicator** → the slots of
  their role, **Automatic**, or **Change Role** → another role → a slot.
- *Party list*: click (left or right) the indicator beside a member's row (see below) for the same choices.
- *Settings window*: the *Role assignment* tab lists the current party with a dropdown per member.

Roles set by chat or by hand always win over automatic ones, and the rest of the party moves out of the way. They
are forgotten when you leave the party, or with `/pie reset`.

**Party list**

- Optionally shows each member's role indicator to the left of their row on the party list, in the same colours
  and style as on the nameplates. Click one (left or right) for the same choices as *Right-click* above, in the
  game's own menu.
- The indicators are part of the game's party list, so other windows cover them like the rest of the party list.
  They are only shown when you are in a party, or while *Preview on everyone nearby* is ticked.
- *Distance* moves them away from the party list (0 to 200); at 0 they cover the job icon.
- Clicks on an indicator stop there and never target anything behind it. In combat they can be let through
  instead (*Ignore mouse clicks in combat*, on by default), so holding the right mouse button over an indicator
  still turns the camera.

## Installing

1. In game, open `/xlsettings` → **Experimental** → **Custom Plugin Repositories**.
2. Add this URL, tick *Enabled*, and save:

   ```
   https://raw.githubusercontent.com/EvolvedXIV/releases/main/repo.json
   ```

3. Open `/xlplugins`, search for **Party Icons Evolved** and install it.

Updates then arrive through the plugin installer like any other plugin. The same repository URL lists every
EvolvedXIV plugin, so it only has to be added once.

## Usage

| Command      | Effect                                  |
|--------------|-----------------------------------------|
| `/pie`       | Open the settings window                |
| `/pie reset` | Forget all manually assigned roles      |

Tick **Preview on everyone nearby** at the top of the settings window to apply your settings to every player
around you (and yourself) while the window is open, and to show the role indicators beside the party list – no
party needed to try things out.

Nameplates are left alone in PvP. Running this next to xivPartyIcons is not recommended, as both would edit the
same nameplates.

## Building

Requires the .NET 10 SDK and a Dalamud installation (XIVLauncher installs one; otherwise point `DALAMUD_HOME` at
an extracted [Dalamud distribution](https://goatcorp.github.io/dalamud-distrib/latest.zip)).

```
dotnet build PartyIconsEvolved.sln -c Release
dotnet test PartyIconsEvolved.Tests -c Release
```

The plugin ends up in `PartyIconsEvolved/bin/x64/Release/`. To load it in game, add that folder under
*Dalamud Settings → Experimental → Dev Plugin Locations*.

The tests cover the parts that do not need the game (role parsing, role assignment, name shortening) and run on
any platform.

Notes on the Dalamud API, the toolchain and the release process shared by all EvolvedXIV plugins live in
[EvolvedXIV/dalamud_reference](https://github.com/EvolvedXIV/dalamud_reference).

## Releasing

1. Bump `<Version>` in `PartyIconsEvolved/PartyIconsEvolved.csproj` and push to the default branch.
2. Run the **Release** workflow (GitHub → Actions → Release → Run workflow, on the default branch).
3. Commit the updated `repo.json` to [EvolvedXIV/releases](https://github.com/EvolvedXIV/releases), the
   repository Dalamud reads.

The workflow builds and tests the plugin and publishes a GitHub release `v<version>` here with
`PartyIconsEvolved.zip`. It needs no secrets. Its run summary shows `repo.json` with this plugin's entry
regenerated by `scripts/make_repo_json.py` from the plugin manifest (entries of other plugins are left alone);
committing that file is what makes the new version show up in game.

## Layout

| Path                              | What it does                                                           |
|-----------------------------------|------------------------------------------------------------------------|
| `PartyIconsEvolved/Nameplates/`   | Nameplate text, the native job icon node, and the update lifecycle     |
| `PartyIconsEvolved/Roles/`        | Roles, assignment rules, the chat listener and the right-click menu    |
| `PartyIconsEvolved/Game/`         | Party tracking and job data                                            |
| `PartyIconsEvolved/Windows/`      | The settings window                                                    |
| `PartyIconsEvolved/Configuration/`| Saved settings                                                         |

## Credits

Inspired by [xivPartyIcons](https://github.com/nebel/xivPartyIcons) by shdwp, abashby, nebel and contributors,
which this plugin uses as a reference for how to work with nameplates.
