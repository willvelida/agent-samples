# Report archive

A web app reads finished reports from Azure Storage.

- One storage account with a blob container named `reports`.
- The web app has a managed identity. Its principal ID is passed in as the parameter `principalId`.
- The app only reads reports. It never writes or deletes them.
- There must be no way to use the account without Microsoft Entra ID.
