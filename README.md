# QOL

Quality of life for [LocalExile](https://github.com/LocalExile/LocalExile), set up on one web page. One mod, one page:
each update adds a feature.

## Use it

1. Install **QOL** from Waypoint's Browse panel.
2. In game, type `/qol`: the QOL page opens in your browser (`http://127.0.0.1:6136/`).
3. On the menu, turn on the mods you want, then click one to set it up. Every mod is off until you turn it on.

The page only opens on the computer that runs the server.

## QOL Filter

Pick the stats you want. When a magic or rare item beats the one you're wearing, it drops **identified**; the others drop
unidentified.

1. Turn QOL Filter on, open its page and choose the loot filter you use in game. QOL adds a few rules at the top of it.
2. In game, reload the filter: *Options > Game > Item Filter*, the button next to its name. Do it after each change on the
   page.
3. Pick an item type on the page and set how much each stat matters to you. *Try 500 rares* shows what you would get.

Good to know:

- An item is compared with the one of the same type you wear (two rings: the weaker one). With nothing to compare to, or
  with a unique, a fixed score per item type is used; you can change it on the page.
- Items that are not good enough are shown in small grey text. You can hide them instead, or leave them as they are.
- Turn off other mods that identify drops, such as *autoidentify*.

- The official game reads the same loot filter files. Turn QOL Filter off to take its rules out of yours; do it before you
  uninstall the mod too.

Your settings are in `data/mods/qolhub/` and are kept when the mod is updated.

Works with LocalExile 0.9.1-beta. Server mod only: nothing is installed in the game client.

## Contributing

Fixes, ideas and translations are welcome: open an issue, or fork this repository and send a pull request.

- The code is in `Server/`: `Qol.cs` is the page and the menu, and each QOL mod has its own file (`QolFilter.cs`).
- `qol.html` is the page, and `defaults.json` holds the default stats and scores of QOL Filter.
- To try a change, copy `mod.json`, `settings.json`, `defaults.json`, `qol.html` and the files of `Server/` into
  `Mods/Binaries/qolhub/` of your LocalExile. The server loads them by itself.
- Say in the pull request what you changed and how you tried it in game.

## License

Do whatever you want with it: see [LICENSE](LICENSE) (the Unlicense).
