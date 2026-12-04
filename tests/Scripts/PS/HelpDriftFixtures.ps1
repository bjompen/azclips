# Smoke fixtures for build/Test-PSHelpMarkdown.ps1.
#
# Verifies PSL13/PSL14/PSL18 fire on the expected inputs and stay silent on clean input.
# Each scenario runs in a fresh temp module + child pwsh so DLL locks and PlatyPS
# state don't leak across scenarios.
#
# Prereqs: pwsh 7+, Microsoft.PowerShell.PlatyPS 1.0.1 available on the runner.
# Usage:   pwsh -NoProfile -File ./tests/Scripts/PS/HelpDriftFixtures.ps1

$ErrorActionPreference = 'Stop'

$repoRoot   = Resolve-Path (Join-Path $PSScriptRoot '../../..')
$gateScript = Join-Path $repoRoot 'build/Test-PSHelpMarkdown.ps1'
if (-not (Test-Path $gateScript)) { throw "Gate script not found at $gateScript" }
. (Join-Path $repoRoot 'build/PSHelpUri.ps1')

# --- Cmdlet source templates --------------------------------------------------
# Each template compiles to HelpDrift.dll containing one exported Get-TestWidget cmdlet.
# Scenarios pair a "scaffold" template (used to generate the md) with a "validate" template
# (compiled over the same DLL right before the gate runs) to induce specific drift shapes.

$oneParamMandatoryCode = @'
using System.Management.Automation;
namespace HelpDrift {
    [Cmdlet(VerbsCommon.Get, "TestWidget")]
    public class GetTestWidgetCmdlet : PSCmdlet {
        [Parameter(Mandatory = true)] public string Name { get; set; }
        protected override void ProcessRecord() { }
    }
}
'@

$oneParamOptionalCode = @'
using System.Management.Automation;
namespace HelpDrift {
    [Cmdlet(VerbsCommon.Get, "TestWidget")]
    public class GetTestWidgetCmdlet : PSCmdlet {
        [Parameter] public string Name { get; set; }
        protected override void ProcessRecord() { }
    }
}
'@

$twoParamCode = @'
using System.Management.Automation;
namespace HelpDrift {
    [Cmdlet(VerbsCommon.Get, "TestWidget")]
    public class GetTestWidgetCmdlet : PSCmdlet {
        [Parameter(Mandatory = true)] public string Name { get; set; }
        [Parameter] public string Color { get; set; }
        protected override void ProcessRecord() { }
    }
}
'@

$twoParamReversedCode = @'
using System.Management.Automation;
namespace HelpDrift {
    [Cmdlet(VerbsCommon.Get, "TestWidget")]
    public class GetTestWidgetCmdlet : PSCmdlet {
        [Parameter] public string Color { get; set; }
        [Parameter(Mandatory = true)] public string Name { get; set; }
        protected override void ProcessRecord() { }
    }
}
'@

# --- Fixture helpers ----------------------------------------------------------

# Absolute path to System.Management.Automation — pass explicitly rather than by friendly
# name so Roslyn resolves against the running pwsh's SMA rather than a framework fallback.
$smaAssembly = [System.Management.Automation.Cmdlet].Assembly.Location

function New-ScratchModule
{
    param(
        [Parameter(Mandatory)][string]$TempRoot,
        [Parameter(Mandatory)][string]$CmdletCode,
        [Parameter(Mandatory)][string]$SmaAssembly
    )
    # Isolated child pwsh so PlatyPS + Import-Module's DLL locks release when it exits.
    pwsh -NoProfile -Command {
        param($tmp, $code, $sma, $helpUri)
        $ErrorActionPreference = 'Stop'
        $moduleDir = Join-Path $tmp 'HelpDrift'
        New-Item -ItemType Directory -Path $moduleDir -Force | Out-Null
        $dll = Join-Path $moduleDir 'HelpDrift.dll'
        Add-Type -OutputAssembly $dll -TypeDefinition $code -ReferencedAssemblies $sma | Out-Null
        New-ModuleManifest `
            -Path (Join-Path $moduleDir 'HelpDrift.psd1') `
            -RootModule 'HelpDrift.dll' `
            -CmdletsToExport 'Get-TestWidget' `
            -ModuleVersion '1.0.0'

        Import-Module Microsoft.PowerShell.PlatyPS -RequiredVersion 1.0.1
        Import-Module (Join-Path $moduleDir 'HelpDrift.psd1') -Force
        $helpDir = Join-Path $moduleDir 'help'
        New-Item -ItemType Directory -Path $helpDir -Force | Out-Null
        # New-MarkdownCommandHelp emits under <OutputFolder>/<ModuleName>/. Flatten one level so
        # the layout matches src/PS/<Module>/help/<Cmdlet>.md that the gate expects.
        New-MarkdownCommandHelp -ModuleInfo (Get-Module HelpDrift) -HelpUri $helpUri -OutputFolder $helpDir -Force | Out-Null
        Get-ChildItem -Path (Join-Path $helpDir 'HelpDrift') -Filter '*.md' -File |
            Move-Item -Destination $helpDir -Force
        Remove-Item -Path (Join-Path $helpDir 'HelpDrift') -Recurse -Force -ErrorAction SilentlyContinue
    } -Args $TempRoot, $CmdletCode, $SmaAssembly, (Get-AzPowerShellHelpUri -SourceModule HelpDrift -CmdletName Get-TestWidget)
    if ($LASTEXITCODE -ne 0) { throw "New-ScratchModule failed (exit $LASTEXITCODE)" }
}

function Set-ScratchDll
{
    param(
        [Parameter(Mandatory)][string]$ModuleDir,
        [Parameter(Mandatory)][string]$CmdletCode,
        [Parameter(Mandatory)][string]$SmaAssembly
    )
    # Fresh child pwsh so the new DLL isn't loaded/locked in the parent.
    pwsh -NoProfile -Command {
        param($dir, $code, $sma)
        $ErrorActionPreference = 'Stop'
        $dll = Join-Path $dir 'HelpDrift.dll'
        Remove-Item -Path $dll -Force -ErrorAction SilentlyContinue
        Add-Type -OutputAssembly $dll -TypeDefinition $code -ReferencedAssemblies $sma | Out-Null
    } -Args $ModuleDir, $CmdletCode, $SmaAssembly
    if ($LASTEXITCODE -ne 0) { throw "Set-ScratchDll failed (exit $LASTEXITCODE)" }
}

function Test-PackagedHelpUri
{
    param([Parameter(Mandatory)][string]$ModuleDir)

    pwsh -NoProfile -Command {
        param($moduleDir, $buildScript, $expectedUri)
        $ErrorActionPreference = 'Stop'
        $root = Join-Path (Split-Path $moduleDir) 'package'
        $sourceRoot = Join-Path $root 'source'
        $artifactsRoot = Join-Path $root 'artifacts'
        $sourcePs = Join-Path $sourceRoot 'src/PS'
        $stagedPs = Join-Path $artifactsRoot 'PS'
        New-Item -ItemType Directory -Path $sourcePs, $stagedPs -Force | Out-Null
        Copy-Item -LiteralPath $moduleDir -Destination $sourcePs -Recurse
        Copy-Item -LiteralPath $moduleDir -Destination $stagedPs -Recurse

        # Exercise the production publisher without invoking the solution build.
        $ast = [System.Management.Automation.Language.Parser]::ParseFile($buildScript, [ref]$null, [ref]$null)
        foreach ($name in @('ConvertTo-AzclipsModuleMaml', 'Repair-MamlExampleCodeBlocks', 'Publish-AzclipsHelpArtifacts')) {
            $definition = $ast.Find({
                param($node)
                $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name
            }, $true)
            if (-not $definition) { throw "Missing build function '$name'." }
            . ([scriptblock]::Create($definition.Extent.Text))
        }
        Publish-AzclipsHelpArtifacts -RepoRoot $sourceRoot -ArtifactsRoot $artifactsRoot

        Import-Module (Join-Path $stagedPs 'HelpDrift/HelpDrift.psd1') -ErrorAction Stop
        $command = Get-Command 'HelpDrift\Get-TestWidget' -ErrorAction Stop
        if ($command.HelpUri -cne $expectedUri) {
            throw "Packaged command resolved HelpUri '$($command.HelpUri)', expected '$expectedUri'."
        }
        $help = Get-Help -Name 'HelpDrift\Get-TestWidget' -Full -ErrorAction Stop
        if (@($help.RelatedLinks.NavigationLink.Uri) -cnotcontains $expectedUri) {
            throw 'Packaged MAML did not expose the online help link to Get-Help.'
        }
        if ($help.Name -ne 'Get-TestWidget' -or -not $help.Parameters.Parameter) {
            throw 'Packaged full help lost its command name or parameters.'
        }
        Write-Host '[Packaged MAML online help URI] PASS'
    } -Args $ModuleDir, (Join-Path $repoRoot 'build/build.ps1'), (Get-AzPowerShellHelpUri -SourceModule HelpDrift -CmdletName Get-TestWidget)
    if ($LASTEXITCODE -ne 0) { throw "Packaged online help regression failed (exit $LASTEXITCODE)" }
}

# --- Scenario runner ----------------------------------------------------------

function Invoke-Scenario
{
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string]$ScaffoldCode,
        [string]$ValidateCode,
        [scriptblock]$MutateMd,
        [string]$ExpectPsl,
        [string]$ExpectMessage
    )

    Write-Host ("=" * 60)
    Write-Host "Scenario: $Name"
    Write-Host ("=" * 60)

    $shortId = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $tmp = New-Item -ItemType Directory -Path (Join-Path ([System.IO.Path]::GetTempPath()) "helpdrift-$Name-$shortId")

    try
    {
        New-ScratchModule -TempRoot $tmp -CmdletCode $ScaffoldCode -SmaAssembly $smaAssembly

        $moduleDir = Join-Path $tmp 'HelpDrift'
        if ($ValidateCode)
        {
            Set-ScratchDll -ModuleDir $moduleDir -CmdletCode $ValidateCode -SmaAssembly $smaAssembly
        }

        if ($MutateMd)
        {
            & $MutateMd (Join-Path $moduleDir 'help/Get-TestWidget.md')
        }

        Write-Host "Invoking Test-PSHelpMarkdown.ps1 -ModuleRoot $tmp ..."
        $out  = pwsh -NoProfile -File $gateScript -ModuleRoot $tmp 2>&1 | ForEach-Object { $_.ToString() }
        $exit = $LASTEXITCODE

        Write-Host "--- output ---"
        $out | ForEach-Object { Write-Host "  $_" }
        Write-Host "--- exit: $exit ---"

        $joined = ($out -join "`n")

        if ([string]::IsNullOrEmpty($ExpectPsl))
        {
            if ($exit -ne 0) { throw "[$Name] expected exit 0 (clean); got $exit`n$joined" }
            if ($joined -match 'PSL\d+') { throw "[$Name] expected no PSL records; got:`n$joined" }
            Test-PackagedHelpUri -ModuleDir $moduleDir
        }
        else
        {
            if ($exit -eq 0) { throw "[$Name] expected non-zero exit; got 0`n$joined" }
            if ($joined -notmatch $ExpectPsl) { throw "[$Name] expected /$ExpectPsl/ in output; got:`n$joined" }
            if ($ExpectMessage -and -not $joined.Contains($ExpectMessage)) {
                throw "[$Name] expected diagnostic '$ExpectMessage'; got:`n$joined"
            }
        }

        Write-Host "[$Name] PASS`n"
    }
    finally
    {
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# --- Scenarios ----------------------------------------------------------------

# (a) Clean pass — md matches the cmdlet exactly.
Invoke-Scenario -Name 'clean-pass' `
    -ScaffoldCode $twoParamCode `
    -ExpectPsl $null

# (b) Declaration order differs, but parameter semantics are identical — must remain clean.
Invoke-Scenario -Name 'declaration-order-only' `
    -ScaffoldCode $twoParamCode `
    -ValidateCode $twoParamReversedCode `
    -ExpectPsl $null

# (c) Missing param — scaffold md against one-param cmdlet, then swap in two-param DLL.
Invoke-Scenario -Name 'missing-param' `
    -ScaffoldCode $oneParamMandatoryCode `
    -ValidateCode $twoParamCode `
    -ExpectPsl 'PSL14_ParameterDrift'

# (d) Orphan param — scaffold md against two-param cmdlet, then swap in one-param DLL.
Invoke-Scenario -Name 'orphan-param' `
    -ScaffoldCode $twoParamCode `
    -ValidateCode $oneParamMandatoryCode `
    -ExpectPsl 'PSL14_ParameterDrift'

# (e) Required flag flipped — scaffold with Mandatory=true, swap in Mandatory=false DLL.
Invoke-Scenario -Name 'required-flipped' `
    -ScaffoldCode $oneParamMandatoryCode `
    -ValidateCode $oneParamOptionalCode `
    -ExpectPsl 'PSL14_ParameterDrift'

# (f) Schema-corrupt md — clean cmdlet, but stomp the md's frontmatter to unparseable.
#     Either PSL13 (Test-MarkdownCommandHelp fires) or PSL14 (Import-MarkdownCommandHelp
#     throws in the drift-check try/catch) is acceptable — both signal "author must fix".
Invoke-Scenario -Name 'schema-corrupt' `
    -ScaffoldCode $oneParamMandatoryCode `
    -MutateMd {
        param($md)
        Set-Content -Path $md -Value 'not a valid PlatyPS md — no frontmatter, no anything.' -Encoding utf8 -NoNewline
    } `
    -ExpectPsl 'PSL1[34]_'

foreach ($case in @(
    @{ Name = 'missing-help-uri'; Field = '' }
    @{ Name = 'empty-help-uri'; Field = "HelpUri: ''" }
    @{ Name = 'malformed-help-uri'; Field = 'HelpUri: not-a-url' }
    @{ Name = 'wrong-help-module'; Field = 'HelpUri: https://learn.microsoft.com/powershell/module/az.accounts/get-testwidget?view=azps-preview' }
    @{ Name = 'wrong-help-command'; Field = 'HelpUri: https://learn.microsoft.com/powershell/module/az.helpdrift/get-otherwidget?view=azps-preview' }
    @{ Name = 'wrong-help-view'; Field = 'HelpUri: https://learn.microsoft.com/powershell/module/az.helpdrift/get-testwidget?view=azps-latest' }
)) {
    $actualUri = if ($case.Field -in @('', "HelpUri: ''")) {
        '<missing or empty>'
    } else {
        "'$($case.Field.Substring('HelpUri: '.Length))'"
    }
    Invoke-Scenario -Name $case.Name -ScaffoldCode $oneParamMandatoryCode -MutateMd {
        param($md)
        $content = [IO.File]::ReadAllText($md)
        $replacement = if ($case.Field) { "$($case.Field)`n" } else { '' }
        [IO.File]::WriteAllText($md, ($content -replace '(?m)^HelpUri:[^\r\n]*\r?\n', $replacement))
    } -ExpectPsl 'PSL18_InvalidHelpUri' `
        -ExpectMessage "Expected HelpUri 'https://learn.microsoft.com/powershell/module/az.helpdrift/get-testwidget?view=azps-preview'; found $actualUri."
}

# Exercise the authored descriptions without loading product modules or running their commands.
pwsh -NoProfile -Command {
    param($root)
    $ErrorActionPreference = 'Stop'
    Import-Module Microsoft.PowerShell.PlatyPS -RequiredVersion 1.0.1
    $sentence = 'Runs the command in a mode that only reports what would happen without performing the actions.'
    $paths = @(
        'Accounts/help/Connect-AzAccount.md',
        'Accounts/help/Disconnect-AzAccount.md',
        'Compute/help/New-AzVM.md',
        'Compute/help/Remove-AzVM.md',
        'Config/help/Set-AzConfig.md',
        'Config/help/Remove-AzConfig.md',
        'Resources/help/New-AzResourceGroup.md'
    )
    $temp = Join-Path ([IO.Path]::GetTempPath()) ("help-whatif-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp | Out-Null
    try {
        foreach ($relative in $paths) {
            $source = Join-Path $root "src/PS/$relative"
            $name = [IO.Path]::GetFileNameWithoutExtension($source)
            $path = Join-Path $temp "$name.md"
            $help = Import-MarkdownCommandHelp -LiteralPath $source
            $description = ($help.Parameters | Where-Object Name -eq 'WhatIf').Description
            if ($description.Trim() -cne $sentence) { throw "Noncanonical source WhatIf description: $name" }

            # Only the standard WhatIf merge is under test; avoid product imports and metadata drift.
            Set-Item -Path "Function:$name" -Value { [CmdletBinding(SupportsShouldProcess)] param() }
            try {
                New-MarkdownCommandHelp -CommandInfo (Get-Command $name) -OutputFolder $temp -Force | Out-Null
                $fixture = Import-MarkdownCommandHelp -LiteralPath $path
                ($fixture.Parameters | Where-Object Name -eq 'WhatIf').Description = $description
                $fixture | Export-MarkdownCommandHelp -OutputFolder $temp -Force | Out-Null
                foreach ($round in 1..2) {
                    Update-MarkdownCommandHelp -Path $path -NoBackup | Out-Null
                    $updated = Import-MarkdownCommandHelp -LiteralPath $path
                    $actual = ($updated.Parameters | Where-Object Name -eq 'WhatIf').Description
                    if ($actual -cne $description) { throw "$name WhatIf changed after refresh $round" }
                    $occurrences = [regex]::Matches($actual, [regex]::Escape($sentence)).Count
                    if ($occurrences -ne 1) { throw "$name has $occurrences WhatIf sentences after refresh $round" }
                }
                Write-Host "[$name WhatIf repeated refresh] PASS"
            }
            finally {
                Remove-Item -LiteralPath "Function:$name"
            }
        }
    }
    finally {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
} -Args $repoRoot.Path
if ($LASTEXITCODE -ne 0) { throw "WhatIf repeated-refresh regression failed (exit $LASTEXITCODE)" }

Write-Host "All HelpDrift scenarios passed."
# Explicit exit 0: the last Invoke-Scenario invokes the gate which exits 1 on the schema-corrupt
# scenario (asserted-away as expected). Without this, $LASTEXITCODE bleeds into the script's own
# exit code and GitHub Actions marks the step failed despite the visible PASS lines.
exit 0
