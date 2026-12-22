metadata name = 'Account role assignment'
metadata description = 'Assigns one role on an existing Cognitive Services account to one principal.'

import { PrincipalType } from '../types.bicep'

/* Parameters */

@description('Name of the existing Cognitive Services account to scope the assignment to.')
param accountName string

@description('Object ID of the principal that receives the role.')
param principalId string

@description('Type of the principal that receives the role.')
param principalType PrincipalType

@description('Role definition GUID to assign.')
param roleDefinitionId string

/* Resources */

resource account 'Microsoft.CognitiveServices/accounts@2026-09-01' existing = {
  name: accountName
}

resource roleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(account.id, principalId, roleDefinitionId)
  scope: account
  properties: {
    principalId: principalId
    principalType: principalType
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleDefinitionId)
  }
}

/* Outputs */

@description('Role assignment resource ID.')
output id string = roleAssignment.id
