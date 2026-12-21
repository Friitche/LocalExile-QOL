# qolhub — Simplified Chinese edition: modification notice

This is an unofficial Simplified Chinese edition of **QOL Mods (`qolhub`) 1.4.1**, maintained by **maoniufei**.
It is not an official release and is not endorsed by the original author, Friitche. Original copyright remains with its authors.

- Original project: https://github.com/Friitche/LocalExile-QOL
- Upstream main commit: `9963a2268c18095635a93761d9c3941e82f738c8` (tag `qolhub-v1.4.1`)
- Fork: https://github.com/maoniufei/LocalExile-QOL
- Stable source branch: https://github.com/maoniufei/LocalExile-QOL/tree/zh-cn/qolhub
- Modification date: 2026-12-21
- Upstream pull request: https://github.com/Friitche/LocalExile-QOL/pull/1

## License

The original repository's `LICENSE` is the **Unlicense** (public-domain dedication) for Friitche's code; its full text is preserved.
`Server/ServerBridgeLite.cs` is a file from LocalExile Client Extender (LECE), kept verbatim under **GPL-2.0**;
full text in `LICENSE-LECE.txt`. The localized source branch and the release archive include that unmodified source file.
The modification notice and other files added here are made available under the repository's Unlicense; the LECE file keeps GPL-2.0.

## Files changed in this fork

The following files were added or changed for the Simplified Chinese page, settings, server replies, and display names.
`Server/QolHubZhData.cs` is generated display data embedded with the source; it contains no runtime lookup to another mod or dictionary.
The client source overlay keeps the shortcut and adds the optional **QOL 模组** HUD button (`showHudButton`); the
client assembly is built from that reviewed source, not from the official release asset.

```text
README.md
Server/AutoFlask.cs
Server/Qol.cs
Server/QolCampaign.cs
Server/QolFilter.cs
Server/QolHubZh.cs
Server/QolHubZhData.cs
Server/ScoreKey.cs
Client/QolClientMod.cs
defaults.json
mod.json
qol.html
settings.json
```
