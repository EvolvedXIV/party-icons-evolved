# Party Icons Evolved

A Dalamud plugin for FINAL FANTASY XIV. Build and test commands are in `README.md`.

For Dalamud API knowledge, toolchain setup, gotchas and the release process, use the `dalamud-plugin` skill in
[EvolvedXIV/dalamud_reference](https://github.com/EvolvedXIV/dalamud_reference): attach that repository to the
session (it loads the skill automatically), or clone it and read `.claude/skills/dalamud-plugin/SKILL.md`.
Record what you learn here in that skill, not in this repository, following its "Adding to this skill" rules: facts
about the API in `reference/`, what this plugin built and why in `extras/`, one pull request there per session.

`scripts/make_repo_json.py` and `.github/workflows/` have template copies in that skill (`templates/`, with the
name replaced by `MyPlugin`). Keep both in step when changing either.

The Release workflow only publishes the GitHub release here. This plugin's entry in `repo.json` in
[EvolvedXIV/releases](https://github.com/EvolvedXIV/releases) is then committed directly (generate it with
`scripts/make_repo_json.py`; the run summary shows the result). There is no `RELEASES_TOKEN` secret, by choice.
