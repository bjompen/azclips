# Local Observability Stack

A one-command local trace backend (Jaeger) for viewing traces/spans from
Debug-build `az` and PowerShell runs in real time, instead of remote Aria.

## Using local observability

### Prerequisites

- [Install Podman Desktop](https://podman-desktop.io/docs/installation) and complete onboarding.
- Install the Podman-native [podman-compose provider](https://github.com/containers/podman-compose#installation).
- See [Running Compose files](https://podman-desktop.io/docs/compose/running-compose) for Compose usage and the Desktop Containers view.

Use `podman-compose`; Docker Engine and Docker Desktop are not required.
If another provider is selected, set `PODMAN_COMPOSE_PROVIDER` to `podman-compose`
(see [environment variable syntax](#environment-variable-syntax) and the
[Podman Compose reference](https://docs.podman.io/en/latest/markdown/podman-compose.1.html)).

### Start / stop

From the repository root, start the stack:

```text
podman compose -f tools/observability/docker-compose.yml up -d
```

Open the UI at http://localhost:16686.
Podman Desktop also displays the containers in its Containers view.

To stop and remove the stack:

```text
podman compose -f tools/observability/docker-compose.yml down
```

### Send traces locally

Build the solution in Debug, then select local-only telemetry in the terminal
where you will launch the built CLI, PowerShell session, or Agent:

```text
dotnet build azclips.slnx -c Debug
```

Set `AZCLIPS_TELEMETRY_TARGET` to `local` using the syntax for your shell below.
Start or restart the application from that terminal so it inherits the setting.
Run an operation, then open http://localhost:16686, select the service, and click
**Find Traces** to inspect activities/spans, durations, and tags. Make sure you
are running the Debug-built application, not an installed Release version.
Telemetry must be enabled (`telemetry.enabled` defaults to `true`).

#### Environment variable syntax

| Shell | Local-only telemetry |
|---|---|
| Bash/zsh | `export AZCLIPS_TELEMETRY_TARGET=local` |
| PowerShell | `$env:AZCLIPS_TELEMETRY_TARGET = 'local'` |
| Windows Command Prompt | `set "AZCLIPS_TELEMETRY_TARGET=local"` |

Use the same syntax with the appropriate name and value for
`PODMAN_COMPOSE_PROVIDER` and the port overrides below. Settings apply to the
current terminal and applications launched from it.

### Overriding ports

Two host ports can be overridden if they're already in use:

| Variable | Default | What it changes |
|---|---|---|
| `AZCLIPS_OTLP_PORT` | `4317` | The OTLP/gRPC port used by the app and stack. |
| `AZCLIPS_JAEGER_UI_PORT` | `16686` | The host port the rebranded UI is served on. |

For example, set `AZCLIPS_OTLP_PORT` to `14317` and `AZCLIPS_JAEGER_UI_PORT`
to `26686` using your shell's syntax above, before starting both the stack and
the application. The app then exports to http://localhost:14317 and the UI opens
at http://localhost:26686.

### Check traces

1. Confirm readiness: `podman ps --filter name=azclips-jaeger` shows both containers as `healthy`.
2. Open http://localhost:16686/api/services to check the API response; an empty `data` array is expected before any traces arrive.
3. Run a Debug-build command with local telemetry enabled, e.g. `az group list`.
4. Open http://localhost:16686, pick the service, and confirm the trace/spans appear.

## Behind the scenes

### Telemetry routing

Telemetry direction is chosen by a hidden, developer-only switch:

- **Debug builds** default to **both** Local and Remote (traces go to Jaeger on
  `localhost:4317` **and** Aria simultaneously).
- **Release builds** default to **Remote only** (Aria / OneCollector).
- Override a Debug build with the environment variable `AZCLIPS_TELEMETRY_TARGET`,
  which accepts `local`, `remote`, or `both`. **Release builds ignore this variable
  entirely** — the suppression is deliberate and cannot be overridden at runtime.

The routing switch and port overrides are intentionally **not** part of
`az config` — they never appear in `config get/list/set` or tab-completion.
`telemetry.enabled` still controls whether telemetry is emitted at all.
The app exports locally to `localhost`; the OTLP HTTP ingest port stays fixed
at `4318`.

CLI/TUI buffer spans to disk and replay them after each command exits, so local
traces appear within the per-command replay cadence (near-real-time).
PowerShell/Agent export inline (immediate).

To verify remote-only routing, set `AZCLIPS_TELEMETRY_TARGET` to `remote`,
restart any long-running application, re-run a command, and confirm no **new**
trace appears locally.

### UI branding

The UI on `localhost:16686` is served through a small nginx reverse proxy (`ui`
service) that rebrands the stock Jaeger UI **without forking it**: it injects a
CSS overlay that swaps the logo and renames the top-left wordmark to **Azclips**.
Jaeger itself is unchanged and no longer publishes `16686` directly.

To change the logo, replace the SVG (or PNG) at:

```
tools/observability/branding/logo.svg
```

then restart the `ui` service (`podman compose ... up -d`). No rebuild needed —
the file is served live from the mounted `branding/` folder. `logo.svg` currently
holds the Azure logo; replace that file to use a different mark. To adjust the
wordmark or styling, edit the `sub_filter` rule in `nginx.conf`.
