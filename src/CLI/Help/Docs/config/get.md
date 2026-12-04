---
summary: Retrieve a configuration value.
status: ga
schema: 1.0.0
online version: https://learn.microsoft.com/cli/azure/config?view=azure-cli-preview#az-config-get
---

Description: Get the current value of a configuration setting by key. Configuration keys use dot notation (e.g., clients.cli.output.format, core.logging.level). If the key is not found, an error is displayed.

### Get output format setting

```bash
az config get --key clients.cli.output.format
```

### Get output as JSON

```bash
az config get --key clients.cli.output.format --output json
```

### Get output as a table

```bash
az config get --key clients.cli.output.format --output table
```

### Query the configuration value

```bash
az config get --key clients.cli.output.format --query "value"
```
