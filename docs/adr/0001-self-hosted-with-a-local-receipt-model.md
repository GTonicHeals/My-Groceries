# Self-hosted, with receipts read by a local model

My Groceries is a self-hosted app: one `docker compose up` runs the app and Ollama on the host's own machine. Receipt photos are read by an open-source vision model on that machine's GPU, never by a hosted model API. Self-hosters need no paid API account, and receipt photos (what you bought, where and when) never leave the machine.

The app has accounts, and each account's data is its own. An instance can be private (for example reached only through `tailscale serve`) or public (through Tailscale Funnel or a reverse proxy). In both cases it is served over HTTPS on a stable hostname, because passkeys, the camera, location and the offline copy all require it.

## Considered options

- **Hosted model API for reading receipts.** Rejected: it would require every self-hoster to have a paid API account, and receipts would leave the machine.
- **Single-user app with no sign-in, protected only by a private network.** Rejected: an instance may be public, and a household may share one.

## Consequences

- If the host machine is off, the app is unreachable. The phone keeps an offline copy of the account's price history, so verdicts still work and new sightings wait on the phone until the app is back.
- If no Ollama is configured, receipt reading is turned off. Everything else still works.
- Reading receipts is the costliest thing a stranger could ask for on a public instance, so each account has a daily receipt limit, and the host can close registration.
- Passkeys are tied to the hostname. Changing it means signing in with a password and adding passkeys again.
- The receipt reader stays behind one interface, so the model can be swapped without touching the rest of the app.
