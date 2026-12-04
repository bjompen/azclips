---
summary: List all resource groups in a subscription.
status: ga
schema: 1.0.0
online version: https://learn.microsoft.com/cli/azure/group?view=azure-cli-preview#az-group-list
---

Description: Retrieve a list of all resource groups in the specified Azure subscription. If no subscription ID is provided, the default subscription from your current login context is used. Output includes group names and locations.

### List all resource groups

```bash
az group list --subscription-id 00000000-0000-0000-0000-000000000000
```

### List using default subscription

```bash
az group list
```
