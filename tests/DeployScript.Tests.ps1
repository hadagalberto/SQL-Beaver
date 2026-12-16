$ErrorActionPreference = 'Stop'

# Read only the function definition. The deploy script's normal entry point would use SSMS.
$tokens = $parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot '../deploy.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors) { throw ($parseErrors | Out-String) }
$installerFunction = $ast.Find({
    param($node)
    $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
        $node.Name -eq 'Invoke-SqlBeaverVsixInstaller'
}, $true)
if (-not $installerFunction) { throw 'Missing installer invocation function' }
. ([scriptblock]::Create($installerFunction.Extent.Text))

function New-FakeProcess($ExitCode, $Completes) {
    $process = [pscustomobject]@{
        ExitCode = $ExitCode; Completes = $Completes; Killed = $false; Disposed = $false
    }
    $process | Add-Member ScriptMethod WaitForExit {
        param($milliseconds)
        if ($milliseconds -le 0 -or $milliseconds -gt 600000) { throw 'Unbounded installer wait' }
        return $this.Completes
    }
    $process | Add-Member ScriptMethod Kill { $this.Killed = $true }
    $process | Add-Member ScriptMethod Dispose { $this.Disposed = $true }
    return $process
}

function Test-InstallerOutcome($ExitCode, $Completes, $ExpectedError) {
    function Start-Process($FilePath, $ArgumentList, [switch]$PassThru, $WindowStyle) {
        if ($FilePath -ne 'synthetic-installer.exe' -or $ArgumentList -cne '"synthetic directory\build.vsix"' -or
            -not $PassThru -or $WindowStyle -ne 'Hidden') {
            throw 'Unexpected installer invocation'
        }
        return $fakeInstaller
    }

    $fakeInstaller = New-FakeProcess $ExitCode $Completes

    $errorMessage = $null
    try { Invoke-SqlBeaverVsixInstaller 'synthetic-installer.exe' 'synthetic directory\build.vsix' }
    catch { $errorMessage = $_.Exception.Message }

    if ($errorMessage -ne $ExpectedError -or -not $fakeInstaller.Disposed -or $fakeInstaller.Killed -ne (-not $Completes)) {
        throw "Unexpected installer outcome for exit=$ExitCode completes=$Completes ($errorMessage)"
    }
}

# The existing standalone installer accepts 0 and 1001. Other results must fail the script.
Test-InstallerOutcome 0 $true $null
Test-InstallerOutcome 1001 $true $null
Test-InstallerOutcome 5 $true 'VSIXInstaller retornou código 5.'
Test-InstallerOutcome 0 $false 'VSIXInstaller excedeu o tempo limite de 10 minutos.'

function Test-ScriptOutcome($Name, $Options, $Scenario, $ExpectedExit, $ExpectedMessage, $ExpectedActions) {
    $repo = Split-Path -Parent $PSScriptRoot
    $package = Join-Path $repo 'dist\SqlBeaver.vsix'
    $fakeRoot = Join-Path $PSScriptRoot 'synthetic ssms'
    $fakeSsms = Join-Path $fakeRoot 'Ssms.exe'
    $fakeInstallerExe = Join-Path $fakeRoot 'VSIXInstaller.exe'
    $extensions = Join-Path $fakeRoot 'Extensions'
    $extension = Join-Path $extensions 'sql-beaver'
    $data = Join-Path $fakeRoot 'SqlBeaver'
    $archive = Join-Path $fakeRoot 'SqlBeaverDeploy.zip'
    $actions = [System.Collections.Generic.List[string]]::new()
    $fakeProcess = New-FakeProcess $(if ($Scenario -in 'InstallerFails', 'MergeFails') { 5 } else { 0 }) $true

    # Isolate discovery, filesystem changes and launched programs from the real machine.
    function Test-Path($Path) {
        switch ($Path) {
            $package { return $Scenario -ne 'MissingPackage' }
            $fakeInstallerExe { return $Scenario -ne 'NoInstaller' }
            $fakeSsms { return $true }
            $extensions { return $true }
            $data { return $true }
            default { return $false }
        }
    }
    function Get-Process($Name) { if ($Scenario -eq 'SsmsOpen') { return $true } }
    function Get-ItemProperty($Path) {
        if ($Scenario -ne 'NoSsms') { return @{ '(default)' = $fakeSsms } }
    }
    function Get-ChildItem($Path, [switch]$Directory, [switch]$Recurse, $Filter) {
        if ($Filter -eq 'SqlBeaver.dll' -and $Path -eq $extensions -and $Scenario -ne 'NoExtension') {
            return @{ Directory = @{ FullName = $extension } }
        }
    }
    function Remove-Item($Path, [switch]$Recurse, [switch]$Force) {
        if ($Path -eq $extension) {
            $actions.Add('remove extension')
            if ($Scenario -eq 'RemovalDenied') { throw 'Synthetic access denied' }
        } elseif ($Path -eq $data) {
            $actions.Add('remove data')
        } elseif ($Path -eq $archive) {
            $actions.Add('remove archive')
        } else {
            throw "Unexpected removal: $Path"
        }
    }
    function New-Item($Path, $ItemType, [switch]$Force) { }
    function Get-Item($Path) { return [pscustomobject]@{ LastWriteTime = $null } }
    function Copy-Item($Path, $Destination, [switch]$Force) {
        if ($Path -eq $package -and $Destination -eq $archive) { $actions.Add('copy package') }
        elseif ($Destination -eq $extension -and $Path.EndsWith('\*.dll')) { $actions.Add('copy DLLs') }
        elseif ($Destination -eq $extension -and $Path.EndsWith('\*.pkgdef')) { $actions.Add('copy package definitions') }
        else { throw "Unexpected copy: $Path to $Destination" }
    }
    function Expand-Archive($Path, $DestinationPath) {
        if ($Path -ne $archive -or "$DestinationPath.zip" -ne $archive) { throw 'Unexpected archive location' }
        $actions.Add('expand package')
    }
    function Start-Process($FilePath, $ArgumentList, [switch]$PassThru, $WindowStyle) {
        if (-not $PassThru -or $WindowStyle -ne 'Hidden') { throw 'Unexpected process options' }
        if ($FilePath -eq $fakeInstallerExe -and $ArgumentList -ceq ('"' + $package + '"')) {
            $actions.Add('install package')
        } elseif ($FilePath -eq $fakeSsms -and $ArgumentList -eq '/updateconfiguration') {
            $actions.Add('merge configuration')
        } else {
            throw "Unexpected process: $FilePath $ArgumentList"
        }
        return $fakeProcess
    }

    $originalLocal = $env:LOCALAPPDATA
    $originalTemp = $env:TEMP
    $originalError = [Console]::Error
    $stderr = [System.IO.StringWriter]::new()
    try {
        $env:LOCALAPPDATA = $fakeRoot
        $env:TEMP = $fakeRoot
        [Console]::SetError($stderr)
        $bindings = @{}
        $unexpected = @()
        foreach ($option in $Options) {
            if ($option -in '-Install', '-PurgeData') { $bindings[$option.Substring(1)] = $true }
            else { $unexpected += $option }
        }
        $output = & (Join-Path $repo $Name) @bindings @unexpected 3>&1 6>&1
        $code = $LASTEXITCODE
        $message = $stderr.ToString().TrimEnd()
    } finally {
        [Console]::SetError($originalError)
        $stderr.Dispose()
        $env:LOCALAPPDATA = $originalLocal
        $env:TEMP = $originalTemp
    }

    if ($code -ne $ExpectedExit -or ($actions -join ',') -ne ($ExpectedActions -join ',')) {
        throw "Unexpected $Name outcome in $Scenario (exit $code, actions $actions). $message"
    }
    if ($ExpectedExit -ne 0) {
        if ($message -notlike "[[]erro] SQL Beaver: *$ExpectedMessage*" -or $message -match '[\r\n]' -or
            ($output -join "`n") -match 'Pronto|Abra o SSMS e confira') {
            throw "Expected a single actionable error in $Scenario. $message"
        }
    } elseif ($message) {
        throw "Unexpected error in $Scenario. $message"
    }
    if ($actions -contains 'install package' -or $actions -contains 'merge configuration') {
        if (-not $fakeProcess.Disposed) { throw "Process handle leaked in $Scenario" }
    }
    if ($Scenario -eq 'MergeFails' -and (($output -join "`n") -notmatch 'retornou código 5' -or
        ($output -join "`n") -match 'Configuração (do shell re-)?mesclada')) {
        throw 'A failed shell merge must warn and cannot report a successful merge.'
    }
}

# README promises a closed SSMS, a built VSIX and preservation unless -PurgeData is supplied.
Test-ScriptOutcome 'deploy.ps1' @('-Install') 'MissingPackage' 1 'MSBuild' @()
Test-ScriptOutcome 'deploy.ps1' @('-Install') 'SsmsOpen' 1 'Feche o SSMS' @()
Test-ScriptOutcome 'deploy.ps1' @('-Install') 'NoSsms' 1 'Nenhuma instalação do SSMS' @()
Test-ScriptOutcome 'deploy.ps1' @('-Install') 'NoInstaller' 1 'VSIXInstaller.exe não encontrado' @()
Test-ScriptOutcome 'deploy.ps1' @('-Install') 'InstallerFails' 1 'retornou código 5' @('install package')
Test-ScriptOutcome 'deploy.ps1' @('-Install') 'Installed' 0 $null @('install package')
Test-ScriptOutcome 'deploy.ps1' @() 'NoExtension' 1 'deploy.ps1 -Install' @()
Test-ScriptOutcome 'deploy.ps1' @() 'MergeFails' 0 $null @('copy package', 'expand package', 'remove archive', 'copy DLLs', 'copy package definitions', 'merge configuration')
Test-ScriptOutcome 'deploy.ps1' @('-Unknown') 'Installed' 1 'Uso:' @()
Test-ScriptOutcome 'uninstall.ps1' @() 'SsmsOpen' 1 'Feche o SSMS' @()
Test-ScriptOutcome 'uninstall.ps1' @() 'Preserve' 0 $null @('remove extension', 'merge configuration')
Test-ScriptOutcome 'uninstall.ps1' @('-PurgeData') 'Purge' 0 $null @('remove extension', 'merge configuration', 'remove data')
Test-ScriptOutcome 'uninstall.ps1' @('-PurgeData', '-Unknown') 'Purge' 1 'Uso:' @()
Test-ScriptOutcome 'uninstall.ps1' @('-PurgeData') 'RemovalDenied' 1 'remoção ficou incompleta' @('remove extension', 'merge configuration')
Test-ScriptOutcome 'uninstall.ps1' @() 'MergeFails' 0 $null @('remove extension', 'merge configuration')

# CI executes every build/test command shown in CONTRIBUTING. Check that edits to
# the Markdown examples keep using the same commands as the workflow.
$contributing = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot '../CONTRIBUTING.md')
$workflow = (Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot '../.github/workflows/ci.yml')) -replace '\s+', ' '
$blocks = [regex]::Matches($contributing, '(?m)^```powershell\r?\n([\s\S]*?)^```')
if ($blocks.Count -ne 2) { throw 'Expected setup and packaging command examples' }
foreach ($block in $blocks) {
    foreach ($line in ($block.Groups[1].Value.Trim() -split '\r?\n')) {
        if (-not $workflow.Contains($line)) { throw "Documented command is missing from CI: $line" }
    }
}
Write-Output '20 PowerShell tests passed.'
