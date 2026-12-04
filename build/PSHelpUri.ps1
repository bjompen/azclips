. (Join-Path $PSScriptRoot 'Get-AzPackageName.ps1')

function Get-AzPowerShellHelpUri
{
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory)][string]$SourceModule,
        [Parameter(Mandatory)][string]$CmdletName
    )

    $config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ps-docs-sync.config.json') -Raw -ErrorAction Stop |
        ConvertFrom-Json -ErrorAction Stop
    if ([string]::IsNullOrWhiteSpace($config.downloadHelpLinkBase) -or
        [string]::IsNullOrWhiteSpace($config.moniker))
    {
        throw 'PowerShell docs configuration must define downloadHelpLinkBase and moniker.'
    }

    $moduleName = (Get-AzPackageName -SourceModule $SourceModule).ToLowerInvariant()
    $commandName = $CmdletName.ToLowerInvariant()
    return "$($config.downloadHelpLinkBase.TrimEnd('/'))/$moduleName/${commandName}?view=$($config.moniker)"
}

function Set-AzPowerShellHelpUri
{
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory)][string]$Content,
        [Parameter(Mandatory)][string]$SourceModule,
        [Parameter(Mandatory)][string]$CmdletName
    )

    $frontmatter = [regex]::Match($Content, '(?ms)\A---\r?\n(?<fields>.*?)^---(?:\r?\n|\z)')
    if (-not $frontmatter.Success)
    {
        throw "Expected YAML frontmatter in help for '$SourceModule\$CmdletName'."
    }

    $fields = $frontmatter.Groups['fields']
    $pattern = [regex]'(?m)^HelpUri:[^\r\n]*'
    $matches = $pattern.Matches($fields.Value)
    if ($matches.Count -gt 1)
    {
        throw "Expected at most one HelpUri field in help for '$SourceModule\$CmdletName'."
    }

    $uri = Get-AzPowerShellHelpUri -SourceModule $SourceModule -CmdletName $CmdletName
    $field = "HelpUri: $uri"
    if ($matches.Count -eq 1)
    {
        $updated = $pattern.Replace($fields.Value, $field, 1)
    }
    else
    {
        $newline = if ($Content.StartsWith("---`r`n")) { "`r`n" } else { "`n" }
        $updated = "$field$newline$($fields.Value)"
    }

    return $Content.Substring(0, $fields.Index) + $updated + $Content.Substring($fields.Index + $fields.Length)
}
