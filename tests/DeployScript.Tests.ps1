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

function Start-Process($FilePath, $ArgumentList, [switch]$PassThru) {
    if ($FilePath -ne 'synthetic-installer.exe' -or $ArgumentList -cne '"synthetic directory\build.vsix"' -or -not $PassThru) {
        throw 'Unexpected installer invocation'
    }
    return $script:fakeInstaller
}

function Test-InstallerOutcome($ExitCode, $Completes, $ExpectedError) {
    $script:fakeInstaller = [pscustomobject]@{
        ExitCode = $ExitCode; Completes = $Completes; Killed = $false; Disposed = $false
    }
    $fakeInstaller | Add-Member ScriptMethod WaitForExit {
        param($milliseconds)
        if ($milliseconds -le 0 -or $milliseconds -gt 600000) { throw 'Unbounded installer wait' }
        return $this.Completes
    }
    $fakeInstaller | Add-Member ScriptMethod Kill { $this.Killed = $true }
    $fakeInstaller | Add-Member ScriptMethod Dispose { $this.Disposed = $true }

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
Write-Output '4 deployment script tests passed.'
