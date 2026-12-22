metadata name = 'Club Run Coach shared types'
metadata description = 'Shared types and defaults for the Club Run Coach Azure resources.'

/* Types */

@export()
@description('Pricing tier for the Content Safety account.')
type ContentSafetySku = 'F0' | 'S0'

@export()
@description('Principal types that can receive the data-plane roles.')
type PrincipalType = 'User' | 'Group' | 'ServicePrincipal'

@export()
@sealed()
@description('Azure OpenAI model deployment settings.')
type ModelDeployment = {
  @description('Deployment name the app calls.')
  name: string

  @description('Model name in the Azure OpenAI catalog.')
  modelName: string

  @description('Model version.')
  modelVersion: string

  @description('Deployment SKU, such as GlobalStandard.')
  skuName: string

  @description('Capacity in thousands of tokens per minute.')
  capacity: int
}

/* Defaults */

@export()
@description('Default model deployment: gpt-5-mini on GlobalStandard with 30K tokens per minute.')
var modelDeploymentDefaults ModelDeployment = {
  name: 'gpt-5-mini'
  modelName: 'gpt-5-mini'
  modelVersion: '2025-08-07'
  skuName: 'GlobalStandard'
  capacity: 30
}
