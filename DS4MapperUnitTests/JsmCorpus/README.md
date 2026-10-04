# JSM corpus

Real JoyShockMapper text used by the Jsm tests (`JsmCorpusStructureTests` and the
later steps). Nothing in here is written by hand. All files are embedded in the
test assembly by `DS4MapperUnitTests.csproj`, and `.gitattributes` in this
folder stops git from changing their line endings.

## Source

Everything comes from <https://github.com/Electronicks/JoyShockMapper> at commit

    bb69784488937e0a5e21988b966eccd9f04d504e   (master, 2025-10-16)

`JSM_PLAN.md` calls this "JSM 3.6.2". **There is no `v3.6.2` tag or release.** The
newest tag is `v3.6.1`; the 3.6.2 entry in `CHANGELOG.md` is the unreleased state
of `master`. The corpus is pinned to the commit above so it cannot move.

Licence: JoyShockMapper is MIT licensed, `LICENSE-JoyShockMapper.md` is its
`LICENSE.md` at that commit.

## Files

| Path here | Path in JoyShockMapper |
|---|---|
| `GyroConfigs/Desktop.txt`, `_2Dcalibrate.txt`, `_2Dmouse.txt`, `_2Dtemplate.txt`, `_3Dcalibrate.txt`, `_3Dmouse.txt`, `_3Dtemplate.txt`, `ds4.txt`, `xbox.txt`, `xbox_joycons.txt` | `dist/GyroConfigs/<same name>` |
| `OnReset.txt`, `OnStartup.txt`, `OnReconnect.txt` | `dist/<same name>` |
| `LICENSE-JoyShockMapper.md` | `LICENSE.md` |
| `readme-snippets/NN_sSECTION.txt` | the fenced code blocks of `README.md`, see below |

All thirteen config files were fetched; none is missing.

Fetch command (replace `<file>`):

    curl -fL https://raw.githubusercontent.com/Electronicks/JoyShockMapper/bb69784488937e0a5e21988b966eccd9f04d504e/dist/<file> -o <file>

## README snippets

`readme-snippets/` holds one file per fenced code block of the README at the same
commit (55 blocks), produced by `extract-readme-snippets.ps1` in this folder:

    curl -fL https://raw.githubusercontent.com/Electronicks/JoyShockMapper/bb69784488937e0a5e21988b966eccd9f04d504e/README.md -o README.md
    powershell -File extract-readme-snippets.ps1 -ReadmePath README.md

`NN` is the block number in README order and `SECTION` the nearest numbered
heading above it (`s1.2` is section 1.2). Block text is copied unchanged. A
README block that is not a config script (a list of names with descriptions, an
ASCII diagram) is marked `prose` in `readme-snippets.classification.txt`.
