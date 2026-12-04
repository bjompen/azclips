---
summary: Manage Microsoft Entra users.
status: preview
schema: 1.0.0
online version: https://learn.microsoft.com/cli/azure/msgraph/user?view=azure-cli-preview
---

Description: Look up or list users in your Microsoft Entra tenant.

### List users in the signed-in tenant

```bash
az msgraph user list
```

### Show a user by user principal name

```bash
az msgraph user show --id ada@contoso.com
```
