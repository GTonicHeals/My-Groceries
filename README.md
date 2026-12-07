# My Groceries

A phone-first, self-hosted grocery price tracker that answers one question at the shelf: **is this special really a deal?**

Scan a product and enter its shelf price. My Groceries compares the unit price with your own price history for that product, at every store you shop at, and gives a verdict: best price, deal, not a deal, or not enough history. The store's claimed "regular price" is shown, but it never decides the verdict.

The history fills up from prices you check at the shelf and from receipt photos. Receipts are read by an open-source vision model running on your own machine.

> Status: v1. You can scan and price products at the shelf and get a Verdict (with no signal too), read receipt
> photos into Trips, and send a Trip to My Budget. The vocabulary is in [`GLOSSARY.md`](GLOSSARY.md) and the
> decisions so far are in [`docs/adr/`](docs/adr/).

Built with React 19, TypeScript, Vite, React Router and TanStack Query on the client, and ASP.NET Core (.NET 10)
with SQLite on the server.

## Run it with Docker

```sh
docker compose up --build
```

This builds the app and runs it on port 8081 of this machine only (`127.0.0.1:8081`). Its data (the SQLite
database and the keys that sign cookies) lives in the `mygroceries-data` volume.

To try it, open <http://localhost:8081/> on the same machine, create an account and sign in.

### Serve it over HTTPS on a stable hostname

For real use, My Groceries **must** be served over HTTPS on a hostname that does not change
([ADR 0001](docs/adr/0001-self-hosted-with-a-local-receipt-model.md)). Browsers only allow the camera (barcode
scanning), location (picking the store) and installing the app for offline use on HTTPS pages, and passkeys are
tied to the hostname: change it and everyone has to sign in with a password and add their passkeys again.

Pick one:

- **Private, with Tailscale** (only your tailnet's devices can reach it):
  `tailscale serve --bg 8081` serves it at `https://<machine>.<tailnet>.ts.net`.
- **Public, with Tailscale Funnel**: `tailscale funnel --bg 8081`.
- **Public, behind your own reverse proxy** (Caddy, nginx, Traefik...) that terminates TLS for your domain and
  forwards to `127.0.0.1:8081`, sending `X-Forwarded-Proto` and `X-Forwarded-For`.

The app trusts the `X-Forwarded-*` headers from any sender, so it must only be reachable through the proxy. That
is why the compose file publishes the port on `127.0.0.1` only. If your proxy runs elsewhere, publish the port
only where the proxy can reach it.

### Install it on your phone

Open the HTTPS address in the phone's browser, sign in, then use **Install app** (Chrome) or **Share → Add to Home
Screen** (Safari). The installed app opens with no signal or with the server off: it keeps an offline copy of your
Products, Items, Stores, Chains, cut-offs and settings, refreshed each time it opens online and after each change,
so scanning, picking the Store from GPS and Verdicts still work. A banner says when it shows that saved copy.
Prices you save with no connection wait on the phone and are sent once the server can be reached again.

### Read receipts with a local model

`docker compose up` also starts [Ollama](https://ollama.com) with the machine's NVIDIA GPU (it needs the NVIDIA
Container Toolkit). Its models live in the `ollama-models` volume, and it is reachable only by the app, never
published on the host. Pull the vision model once:

```sh
docker compose exec ollama ollama pull qwen2.5vl:7b
```

Then **Receipts** on the home screen takes or chooses a photo of a receipt, shrinks it on the phone and uploads it.
It's read in the background, one receipt at a time; the screen shows each receipt's status and what was read (store,
date, lines, taxes, total), or asks you to retake a photo it couldn't read. Uploading needs a connection. Photos are
kept in the `mygroceries-data` volume (`App_Data/receipts`), and receipt photos never leave the machine.

Once a receipt is read, **Confirm** it: check the Store, date and total, match each line to an Item, and save it as
a Trip. Its lines join your price history. A line matched once is matched automatically on later receipts from the
same Chain. To send Trips to My Budget, enter your My Budget address and category in **Settings** (each account
has its own): each Trip then gets a **Send to My Budget** link that opens My Budget with the Trip prefilled.

With no `Ollama__Url`, receipt reading is turned off and Receipts are hidden; everything else works. Without a GPU,
remove the `deploy` section of the `ollama` service (reading is then much slower; raise `Receipts__ReadTimeout`).

| Setting | Default | What it does |
| --- | --- | --- |
| `Ollama__Url` | none (the compose file sets `http://ollama:11434`) | Where Ollama is. **Setting it turns receipt reading on.** |
| `Ollama__Model` | `qwen2.5vl:7b` | The vision model that reads receipts. Pull it first. |
| `Ollama__ContextLength` | `16384` | The model's context length in tokens, sent as `num_ctx` on every read. Ollama's own default (4096) is filled by a full-size phone photo and cuts the answer off, so the read fails. Raise it if a read says its answer was cut off. |
| `Ollama__AnswerLength` | `4096` | The most tokens the model may write in one answer, sent as `num_predict` on every read. It stops a model that loops from writing until the read timeout; a real receipt is far shorter. Raise it only if a long receipt is cut off. |
| `Receipts__DailyLimit` | `20` | Receipts each account may upload per day (UTC). Reading is the costliest thing a stranger could ask for on a public instance. |
| `Receipts__ReadTimeout` | `00:03:00` | How long one read may take before the receipt is marked as not read (the user can try again). |

To try a different model, prompt or setting against your own receipt photos, see [tools/receipt-eval](tools/receipt-eval/README.md).

### Settings

Set these as `environment` entries in `docker-compose.yml` (nested settings use `__`):

| Setting | Values | Default | What it does |
| --- | --- | --- | --- |
| `Registration__Mode` | `Open`, `Closed` | `Open` | `Closed` refuses new accounts and hides the sign-up link. Open it to let your household sign up, then close it. |
| `Cookies__RequireHttps` | `true`, `false` | `true` | The compose file sets `false` so you can try the app over plain `http://localhost`. Behind an HTTPS proxy cookies are still marked Secure; remove the setting to refuse plain HTTP entirely. |

Without `Cookies__RequireHttps=false`, the sign-in pages fail over plain HTTP unless the proxy sends
`X-Forwarded-Proto: https`.

### Passkeys

Once signed in, open **Settings → Manage passkeys** to add a passkey on each device (phone, laptop), rename it or
remove it. The sign-in page then offers **Sign in with a passkey** next to the password, which always keeps working.

A passkey belongs to the hostname it was added on (its WebAuthn relying party). By default that is the hostname
in the browser's address bar, so the proxy must pass the original `Host` header through (`tailscale serve` and Caddy
do). **If you change the hostname, existing passkeys stop working:** sign in with your password and add your
passkeys again (see [ADR 0001](docs/adr/0001-self-hosted-with-a-local-receipt-model.md)). Passkeys need HTTPS
(`http://localhost` is the browsers' only exception).

| Setting | Values | Default | What it does |
| --- | --- | --- | --- |
| `Passkeys__ServerDomain` | a domain, e.g. `groceries.example.com` | the request's hostname | Pins the relying party instead of taking it from each request. It must be the hostname you serve on or a parent domain of it. Changing it has the same effect as changing the hostname. |

### Email (optional)

Email is optional. Configure it with the `Email__Smtp__*` settings (same shape as My Budget):

| Setting | Default | What it does |
| --- | --- | --- |
| `Email__Smtp__Host` | none | The SMTP server. **Setting it turns email on.** |
| `Email__Smtp__Port` | `587` | |
| `Email__Smtp__UseStartTls` | `true` | STARTTLS (port 587). `false` lets the client pick, e.g. TLS on connect on port 465. |
| `Email__Smtp__Username`, `Email__Smtp__Password` | none | Secrets: keep them out of files you commit (an `.env` file next to the compose file works). |
| `Email__Smtp__FromAddress`, `Email__Smtp__FromName` | `no-reply@example.invalid`, `My Groceries` | The sender of the mail. |
| `App__PublicUrl` | none | **Required with SMTP**: the address people open the app at, e.g. `https://groceries.example.com`. Every link in an email is built on it, never on the address a request claims, so nobody can get a reset link that points elsewhere. The app refuses to start with SMTP and no valid URL. |

**With SMTP**, a new account must confirm its email before it can sign in (the sign-up page sends a link; the sign-in
page can send it again), and **Forgot your password?** on the sign-in page emails a reset link. Mail only ever
carries a link, never a password.

So that a public instance can't be used to flood someone's inbox, an address gets at most one email of each kind
every 5 minutes, and one client (by IP, as the proxy forwards it) may submit sign-up, Forgot password and Resend
confirmation 5 times in all per 10 minutes (`AccountRateLimit__PermitLimit`, `AccountRateLimit__Window`).

**Without SMTP**, accounts need no confirmation and there is no reset by email. Accounts created without SMTP stay
usable if you turn it on later. To reset a forgotten password, run on the server:

```sh
docker compose exec mygroceries dotnet MyGroceries.Api.dll reset-password someone@example.com
```

It prints a new random password **once**: give it to the account's owner. Their other sign-ins end within a
minute. Passkeys keep working. The command works with SMTP configured too.

### Backup

Back up the `mygroceries-data` volume (`/app/App_Data` in the container). It holds the SQLite database, the receipt
photos waiting to be confirmed **and**
the Data Protection keys (`App_Data/keys`); without the keys, everyone is signed out. The keys are stored
unencrypted on Linux, so protect the volume's access accordingly.

## Develop

Requires the .NET 10 SDK and Node 22+.

```sh
npm ci
dotnet run --project server/MyGroceries.Api --launch-profile https   # server on https://localhost:7290
npm run dev                                                          # client; proxies /api and /Account to it
```

Open the app at `http://localhost:5173`. In Visual Studio, open `server/MyGroceries.slnx`, start `MyGroceries.Api`
with the `https` profile, and it starts `npm run dev` too (unless it is already running) and opens the browser there.

| Command | What it does |
| --- | --- |
| `dotnet test server` | Server tests: the HTTP API against a real SQLite database, with a fake clock |
| `npm test` | Client tests: screens rendered against an API mocked with MSW |
| `npm run typecheck` | Type-check the client |
| `npm run build` | Type-check and build the client to `dist/` (bundled into the server on Release publish) |

The database schema changes through EF Core migrations, applied at startup:

```sh
dotnet ef migrations add <Name> --project server/MyGroceries.Api --output-dir Data/Migrations
```

## License

[MIT](LICENSE)
