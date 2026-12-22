metadata name = 'Azure OpenAI account'
metadata description = 'Deploys an Azure OpenAI account with Entra-only auth and one model deployment.'

import { ModelDeployment } from '../types.bicep'

/* Parameters */

@description('Account name, also used as the custom subdomain.')
param name string

@description('Azure region for the account.')
param location string

@description('Tags applied to the account.')
param tags { *: string }

@description('Model deployment to create in the account.')
param modelDeployment ModelDeployment

/* Resources */

resource account 'Microsoft.CognitiveServices/accounts@2026-09-01' = {
  name: name
  location: location
  tags: tags
  kind: 'OpenAI'
  sku: {
    name: 'S0'
  }
  properties: {
    customSubDomainName: name
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
  }
}

resource deployment 'Microsoft.CognitiveServices/accounts/deployments@2026-09-01' = {
  parent: account
  name: modelDeployment.name
  sku: {
    name: modelDeployment.skuName
    capacity: modelDeployment.capacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: modelDeployment.modelName
      version: modelDeployment.modelVersion
    }
  }
}

/* Outputs */

@description('Account name.')
output name string = account.name

@description('Account endpoint, such as https://<name>.openai.azure.com/.')
output endpoint string = account.properties.endpoint

@description('Model deployment name.')
output deploymentName string = deployment.name
