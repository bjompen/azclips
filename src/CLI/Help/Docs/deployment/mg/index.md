---
summary: Manage ARM deployments at management-group scope.
status: preview
schema: 1.0.0
online version: https://learn.microsoft.com/cli/azure/deployment/mg?view=azure-cli-preview
---

Description: Create, inspect, validate, preview, export, cancel, and delete deployments at management-group scope.

### Create an empty management-group deployment

```bash
az deployment mg create --management-group-id myManagementGroup --location eastus --name myDeployment --template-file ./main.bicep
```
