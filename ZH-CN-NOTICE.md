# qolhub — Simplified Chinese edition: modification notice

This is an unofficial Simplified Chinese edition of **QOL Mods (`qolhub`) 1.5.0**, maintained by **maoniufei**.
It is not an official release and is not endorsed by the original author, Friitche. Original copyright remains with its authors.

- Original project: https://github.com/Friitche/LocalExile-QOL
- Upstream main commit: `a99e11a6e540cc212add48ed30383af997fe3379` (tag `qolhub-v1.5.0`)
- Fork: https://github.com/maoniufei/LocalExile-QOL
- Stable source branch: https://github.com/maoniufei/LocalExile-QOL/tree/zh-cn/qolhub
- Modification date: 2026-12-24
- Upstream pull request: https://github.com/Friitche/LocalExile-QOL/pull/1

## License

The original repository's `LICENSE` is the **Unlicense** (public-domain dedication) for Friitche's code; its full text is preserved.
`Server/ServerBridgeLite.cs` is a file from LocalExile Client Extender (LECE), kept verbatim under **GPL-2.0**;
full text in `LICENSE-LECE.txt`. `Server/QolCurrency.cs` (QOL Vacuum) is based on Currency Aura by EveryDayEngineering and keeps its
**Apache 2.0** license; full text in `LICENSE-APACHE.txt`.
The localized source branch and the release archive include these license-related source files unmodified.
The modification notice and other files added here are made available under the repository's Unlicense; the LECE file keeps GPL-2.0
and the Currency Aura-derived code keeps Apache 2.0.

## Files changed in this fork

The following files were added or changed for the Simplified Chinese page, settings, server replies, and display names.
`Server/QolHubZhData.cs` is generated display data embedded with the source; it contains no runtime lookup to another mod or dictionary.
The client source overlay keeps the shortcut and adds the optional **QOL 模组** HUD button (`showHudButton`), with copies
attached to the Stash and Inventory panels; the client assembly is built from that reviewed source, not from the official
release asset.

```text
README.md
Server/AutoFlask.cs
Server/Qol.cs
Server/QolCampaign.cs
Server/QolCurrency.cs
Server/QolExperience.cs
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
