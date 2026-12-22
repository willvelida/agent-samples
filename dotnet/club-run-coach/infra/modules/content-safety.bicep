metadata name = 'Content Safety account'
metadata description = 'Deploys an Azure AI Content Safety account with Entra-only auth, used for Task Adherence.'

import { ContentSafetySku } from '../types.bicep'

/* Parameters */

@description('Account name, also used as the custom subdomain. (Entra auth needs the custom subdomain.)')
param name string

@description('Azure region for the account. Standalone Task Adherence needs a US region or norwayeast.')
param location string

@description('Tags applied to the account.')
param tags { *: string }

@description('Pricing tier. (F0 is limited to one per subscription and has a monthly cap.)')
param sku ContentSafetySku

/* Resources */

resource account 'Microsoft.CognitiveServices/accounts@2026-09-01' = {
  name: name
  location: location
  tags: tags
  kind: 'ContentSafety'
  sku: {
    name: sku
  }
  properties: {
    customSubDomainName: name
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
  }
}

/* Outputs */

@description('Account name.')
output name string = account.name

@description('Account endpoint, such as https://<name>.cognitiveservices.azure.com/.')
output endpoint string = account.properties.endpoint
