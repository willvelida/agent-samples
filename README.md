# agent-samples

Samples showing how agents work

## Samples

| Sample                                            | What it shows                                                                                                                                                                   | Language                     | Main services                                                                 | Deploys to Azure                                                                                                                                                          |
| ------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------- | ----------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| [Club Run Coach](dotnet/club-run-coach/README.md) | An OWASP ASI01 agent goal hijack through a poisoned tool result, built with Microsoft Agent Framework, with four switchable defences, including Agent Governance Toolkit policy | C# (.NET 10, Blazor, Aspire) | Azure OpenAI (`gpt-5-mini`), Azure AI Content Safety Task Adherence (preview) | Yes: Bicep creates billed Azure OpenAI and Content Safety resources (see [Clean up](dotnet/club-run-coach/README.md#clean-up) in the sample README); the apps run locally |
