BeforeAll {
    $generator = Join-Path $PSScriptRoot '../../build/New-PSHelpMarkdown.ps1'
    $helpUriScript = Join-Path $PSScriptRoot '../../build/PSHelpUri.ps1'
    . $helpUriScript
    $pwshPath = (Get-Process -Id $PID).Path
}

Describe 'PowerShell help date generation' {
    It 'uses invariant dates for scaffolding and refresh with <Culture> and dash separators' -ForEach @(
        @{ Culture = 'en-US' }
        @{ Culture = 'ar-SA' }
    ) {
        $root = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        $build = Join-Path $root 'build'
        $module = Join-Path $root 'src/PS/DateProbe'
        New-Item -ItemType Directory -Path $build, $module -Force | Out-Null
        Copy-Item -LiteralPath $generator -Destination (Join-Path $build 'New-PSHelpMarkdown.ps1')
        foreach ($file in @('PSHelpUri.ps1', 'Get-AzPackageName.ps1', 'ps-docs-sync.config.json')) {
            Copy-Item -LiteralPath (Join-Path (Split-Path $generator) $file) -Destination $build
        }
        Set-Content -LiteralPath (Join-Path $module 'DateProbe.psd1') -Value @'
@{
    RootModule = 'DateProbe.psm1'
    ModuleVersion = '1.0.0'
    GUID = '477fa467-3e81-4aaf-bfee-facfb5c1606a'
    FunctionsToExport = @('Get-DateProbe')
    CmdletsToExport = @()
}
'@
        Set-Content -LiteralPath (Join-Path $module 'DateProbe.psm1') -Value @'
function Get-DateProbe {
    [CmdletBinding()]
    param()
}
'@
        $runner = Join-Path $root 'run.ps1'
        Set-Content -LiteralPath $runner -Value @'
param([string]$Generator, [string]$HelpFile, [string]$Culture)
$ErrorActionPreference = 'Stop'
function pwsh {
    param([switch]$NoProfile, [scriptblock]$Command, [Alias('Args')][object[]]$ArgumentList)
    $original = [System.Globalization.CultureInfo]::CurrentCulture
    $culture = [System.Globalization.CultureInfo]::GetCultureInfo($Culture).Clone()
    $culture.DateTimeFormat.DateSeparator = '-'
    [System.Globalization.CultureInfo]::CurrentCulture = $culture
    try { & $Command @ArgumentList }
    finally { [System.Globalization.CultureInfo]::CurrentCulture = $original }
}
$expected = @([DateTime]::Now.ToString('MM/dd/yyyy', [System.Globalization.CultureInfo]::InvariantCulture))
& $Generator -Module DateProbe
$expected += [DateTime]::Now.ToString('MM/dd/yyyy', [System.Globalization.CultureInfo]::InvariantCulture)
$scaffold = (Select-String -LiteralPath $HelpFile -Pattern '^ms.date:').Line
$expectedUri = 'HelpUri: https://learn.microsoft.com/powershell/module/az.dateprobe/get-dateprobe?view=azps-preview'
if ((Select-String -LiteralPath $HelpFile -Pattern '^HelpUri:').Line -cne $expectedUri) { throw 'Scaffold did not populate HelpUri.' }
$content = [IO.File]::ReadAllText($HelpFile)
[IO.File]::WriteAllText($HelpFile, ($content -replace '(?m)^HelpUri:[^\r\n]*', "HelpUri: ''"))
& $Generator -Module DateProbe -Refresh
$expected += [DateTime]::Now.ToString('MM/dd/yyyy', [System.Globalization.CultureInfo]::InvariantCulture)
$refresh = (Select-String -LiteralPath $HelpFile -Pattern '^ms.date:').Line
if ($scaffold -notin @($expected | ForEach-Object { "ms.date: $_" })) { throw "Invalid scaffold date: $scaffold" }
if ($refresh -notin @($expected | ForEach-Object { "ms.date: $_" })) { throw "Invalid refresh date: $refresh" }
if ((Select-String -LiteralPath $HelpFile -Pattern '^HelpUri:').Line -cne $expectedUri) { throw 'Refresh did not backfill HelpUri.' }
'@
        $output = & $pwshPath -NoProfile -File $runner (Join-Path $build 'New-PSHelpMarkdown.ps1') (Join-Path $module 'help/Get-DateProbe.md') $Culture 2>&1
        $LASTEXITCODE | Should -Be 0 -Because ($output -join "`n")
    }

    Describe 'PowerShell online help metadata' {
        It 'normalizes <Field> without changing other metadata or prose' -ForEach @(
            @{ Field = "HelpUri: ''`n"; Newline = "`n" }
            @{ Field = "HelpUri: https://example.invalid/old`r`n"; Newline = "`r`n" }
            @{ Field = ''; Newline = "`n" }
        ) {
            $content = "---${Newline}${Field}Module Name: Config${Newline}---${Newline}# Get-AzConfig${Newline}${Newline}Authored prose.${Newline}"
            $expected = "HelpUri: https://learn.microsoft.com/powershell/module/az.config/get-azconfig?view=azps-preview$Newline"

            $updated = Set-AzPowerShellHelpUri -Content $content -SourceModule Config -CmdletName Get-AzConfig

            $unchanged = if ($Field) { $content.Replace($Field, '') } else { $content }
            $updated.Replace($expected, '') | Should -BeExactly $unchanged
            $updated | Should -Match ([regex]::Escape($expected))
            (Set-AzPowerShellHelpUri -Content $updated -SourceModule Config -CmdletName Get-AzConfig) |
                Should -BeExactly $updated
        }

        It 'rejects ambiguous duplicate HelpUri fields' {
            $content = "---`nHelpUri: ''`nHelpUri: ''`n---`n# Get-AzConfig"

            { Set-AzPowerShellHelpUri -Content $content -SourceModule Config -CmdletName Get-AzConfig } |
                Should -Throw '*at most one HelpUri*'
        }
    }
}
