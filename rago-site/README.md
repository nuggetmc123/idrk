# Rago Extract website

Plain HTML and CSS, no build step:

- `index.html` - home page
- `privacy.html` - privacy policy (incl. Meta platform data)
- `delete-data.html` - data deletion instructions
- `terms.html` - terms of use
- `site.css`, `assets/icon.png`

## Where it goes live

The repo's GitHub Pages workflow publishes `main` at idrk.dev, so once this folder is on `main`:

- Privacy policy: https://idrk.dev/rago-site/privacy.html
- Data deletion: https://idrk.dev/rago-site/delete-data.html
- Terms: https://idrk.dev/rago-site/terms.html
- Home: https://idrk.dev/rago-site/

Put the privacy policy link in the Meta Developer Dashboard > your app > Distribution > App Metadata (Privacy Policy URL),
and the data deletion link wherever Meta asks for data deletion instructions.

The contact / deletion forms post to the game server (https://game.idrk.dev/privacy), which stores the request and shows it
on the owner panel. The game server also serves the same policy at `/privacy`; keep the two in step when the policy changes.