@{
RootModule = ''
ModuleVersion = '0.1.9'
CompatiblePSEditions = @('Core')
GUID = '7c7b69d5-7b18-4e6c-9c1c-22d0a14e86c5'
Author = 'Microsoft'
CompanyName = 'Microsoft'
Copyright = '(c) Microsoft. All rights reserved.'
Description = 'Rollup module for Azure PowerShell cmdlets'
PowerShellVersion = '7.6'
RequiredModules = @(
    @{ ModuleName = '../Accounts/Accounts.psd1'; ModuleVersion = '0.1.6' },
    @{ ModuleName = '../Network/Network.psd1'; ModuleVersion = '0.1.5' },
    @{ ModuleName = '../KeyVault/KeyVault.psd1'; ModuleVersion = '0.1.4' },
    @{ ModuleName = '../Compute/Compute.psd1'; ModuleVersion = '0.1.7' },
    @{ ModuleName = '../Resources/Resources.psd1'; ModuleVersion = '0.1.7' },
    @{ ModuleName = '../ManagedServiceIdentity/ManagedServiceIdentity.psd1'; ModuleVersion = '0.1.5' },
    @{ ModuleName = '../Config/Config.psd1'; ModuleVersion = '0.1.7' },
    @{ ModuleName = '../MsGraph/MsGraph.psd1'; ModuleVersion = '0.1.7' },
    @{ ModuleName = '../Storage/Storage.psd1'; ModuleVersion = '0.1.3' }
)
FunctionsToExport = @()
CmdletsToExport = @()
VariablesToExport = '*'
AliasesToExport = @()
PrivateData = @{
    PSData = @{
        ReleaseNotes = @'
0.1.9 - 2026-11-29 22:24 UTC
Az.Config 0.1.7
* List effective configuration including built-in defaults with 'Get-AzConfig'.
    - Defaults are now included automatically; '-IncludeDefaults' has been removed. Use '-ConfiguredOnly' to show only file and environment values.
    - 'Get-AzConfig' no longer requires '-Key'; keyed and section reads retain their existing behavior.
    - Remove 'Get-AzConfigList'; use 'Get-AzConfig' for collection and single-setting reads.

'@
    }
}

}
