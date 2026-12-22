metadata name = 'Club Run Coach Azure resources'
metadata description = 'Deploys the resource group, an Azure OpenAI account with a gpt-5-mini deployment, a Content Safety account for Task Adherence, and the data-plane roles the local apps need. Both accounts accept Entra ID tokens only.'

targetScope = 'subscription'

import { ContentSafetySku, ModelDeployment, PrincipalType, modelDeploymentDefaults } from 'types.bicep'

/* Common parameters */

@description('Azure region for the resource group and both accounts. It must offer gpt-5-mini GlobalStandard and standalone Task Adherence.')
param location string = 'eastus'

@description('Short prefix used to derive resource names.')
@minLength(3)
@maxLength(12)
param prefix string = 'clubrun'

@description('Tags applied to the resource group and both accounts.')
param tags { *: string } = {
  workload: 'club-run-coach'
  purpose: 'owasp-asi01-demo'
}

/* Identity parameters */

@description('Object ID that receives the data-plane roles. (Defaults to the identity running the deployment.)')
param principalId string?

@description('Type of the principal that receives the data-plane roles.')
param principalType PrincipalType = 'User'

/* Model parameters */

@description('Azure OpenAI model deployment settings. (Defaults to gpt-5-mini 2025-08-07, GlobalStandard, capacity 30.)')
param modelDeployment ModelDeployment?

/* Content Safety parameters */

@description('Content Safety pricing tier. (F0 is free but limited to one per subscription with a monthly cap; use S0 if F0 is rejected.)')
param contentSafetySku ContentSafetySku = 'F0'

/* Variables */

// A fixed seed keeps names stable, so a redeploy targets the same accounts.
var nameSuffix = uniqueString(subscription().id, prefix, location)
var resourceGroupName = 'rg-${prefix}-${location}'
var openAiAccountName = 'oai-${prefix}-${nameSuffix}'
var contentSafetyAccountName = 'cs-${prefix}-${nameSuffix}'
var assigneeId = principalId ?? deployer().objectId
var model = modelDeployment ?? modelDeploymentDefaults

// Data-plane roles. The apps run locally as the signed-in user, so no managed identity
// or other role is needed.
// Cognitive Services OpenAI User: chat completions and responses on the OpenAI account.
var openAiUserRoleId = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
// Cognitive Services User: Microsoft.CognitiveServices/* data actions, including Task Adherence.
var cognitiveServicesUserRoleId = 'a97b65f3-24c7-4388-baec-2e87135dc908'

/* Resources */

resource resourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: resourceGroupName
  location: location
  tags: tags
}

/* Modules */

module openAi 'modules/openai.bicep' = {
  scope: resourceGroup
  params: {
    name: openAiAccountName
    location: location
    tags: tags
    modelDeployment: model
  }
}

module contentSafety 'modules/content-safety.bicep' = {
  scope: resourceGroup
  params: {
    name: contentSafetyAccountName
    location: location
    tags: tags
    sku: contentSafetySku
  }
}

module openAiRole 'modules/role-assignment.bicep' = {
  scope: resourceGroup
  params: {
    accountName: openAi.outputs.name
    principalId: assigneeId
    principalType: principalType
    roleDefinitionId: openAiUserRoleId
  }
}

module contentSafetyRole 'modules/role-assignment.bicep' = {
  scope: resourceGroup
  params: {
    accountName: contentSafety.outputs.name
    principalId: assigneeId
    principalType: principalType
    roleDefinitionId: cognitiveServicesUserRoleId
  }
}

/* Outputs */

@description('Name of the resource group that holds both accounts.')
output resourceGroupName string = resourceGroup.name

@description('Azure OpenAI endpoint for the AppHost parameter openai-endpoint.')
output openAiEndpoint string = openAi.outputs.endpoint

@description('Model deployment name for the AppHost parameter openai-deployment.')
output openAiDeploymentName string = openAi.outputs.deploymentName

@description('Content Safety endpoint for the AppHost parameter contentsafety-endpoint.')
output contentSafetyEndpoint string = contentSafety.outputs.endpoint
