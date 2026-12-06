# Como contribuir

## Preparação

Use Windows x64, o SDK .NET 10, o runtime .NET Framework 4.8 ou 4.8.1 e
PowerShell. Para empacotar o VSIX, use também o MSBuild x64 completo do Visual
Studio ou Build Tools com suporte a .NET Framework 4.8. Abra um Developer
PowerShell x64 para que `msbuild` aponte para a instalação correta. SSMS 22+ é
necessário apenas para usar a extensão.

## Build, análise estática e testes

Na raiz do repositório, execute na ordem abaixo. A restauração baixa os pacotes
NuGet e verifica avisos de dependências diretas e transitivas. O build faz a
checagem de tipos e roda os analisadores estáticos com avisos tratados como
erros. Esse é o check de lint do projeto.

```powershell
dotnet restore SqlBeaver.slnx -p:NuGetAuditMode=all -p:NuGetAuditLevel=low -warnaserror
dotnet build SqlBeaver.slnx --configuration Release --no-restore --nologo -warnaserror
dotnet test SqlBeaver.slnx --configuration Release --no-build --no-restore --nologo --blame-hang-timeout 60s --blame-hang-dump-type none -- RunConfiguration.TreatNoTestsAsError=true
./tests/DeployScript.Tests.ps1
```

As suítes usam dados sintéticos e rodam sem SSMS, SQL Server, contas ou
credenciais de provedores. Os testes de PowerShell substituem os processos e
as operações da instalação por fakes. Execute esses testes em vez de instalar
ou remover a extensão para verificar uma mudança nos scripts.

## Empacotamento

Execute no Developer PowerShell x64, na raiz do repositório:

```powershell
msbuild SqlBeaver.slnx /p:Configuration=Release /t:Rebuild /restore /v:m
msbuild installer/SqlBeaver.Installer/SqlBeaver.Installer.csproj /p:Configuration=Release /restore /v:m
```

O build completo compila a tabela de comandos VSCT e grava
`dist\SqlBeaver.vsix`. O segundo comando gera
`installer\SqlBeaver.Installer\bin\Release\net48\SqlBeaver-Setup.exe`.
O [workflow de CI](.github/workflows/ci.yml) executa os comandos acima no
Windows. Para instalação e diagnóstico no host, consulte o [README](README.md#instalação).

## Estrutura do projeto

| Caminho | Conteúdo |
| --- | --- |
| `src/SqlBeaver/` | Extensão .NET Framework 4.8, comandos, integração com SSMS e lógica de T-SQL |
| `installer/SqlBeaver.Installer/` | Instalador de linha de comando e download do VSIX |
| `tests/SqlBeaver.Tests/` | Testes xUnit de análise, geração, configuração e instalador |
| `tests/DeployScript.Tests.ps1` | Testes dos scripts `deploy.ps1` e `uninstall.ps1` |
| `docs/` | [Arquitetura](docs/ARCHITECTURE.md), [configuração](docs/CONFIGURATION.md) e registros históricos |

Inclua um teste de regressão para cada correção de comportamento. Use uma
expectativa derivada da especificação ou explique o resultado esperado no
teste. Os exemplos de configuração documentados são carregados pelos testes.
