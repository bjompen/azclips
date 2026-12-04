---
summary: Delete an empty directory.
status: preview
schema: 1.0.0
online version: https://learn.microsoft.com/cli/azure/storage/directory?view=azure-cli-preview#az-storage-directory-delete
---

Description: Delete a directory from a file share. The directory must be empty.

### Delete a directory

```bash
az storage directory delete --account-name mystorageaccount --account-key $ACCOUNT_KEY --share-name myshare --name mydir
```
