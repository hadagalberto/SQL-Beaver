# Arquitetura do SQL Beaver

O SQL Beaver é uma extensão C# para o editor T-SQL do SQL Server Management
Studio (SSMS) 22+ para Windows x64. Oferece autocomplete, lint, formatação,
refatoração, geração de scripts, proteção de execução e recuperação de sessão.

## Pontos de entrada

- [SqlBeaverPackage.cs](../src/SqlBeaver/SqlBeaverPackage.cs) registra os comandos
  de menu e toolbar, o guard de execução, os menus da grid, a coloração de abas e
  os serviços de sessão. A tabela [VSCommandTable.vsct](../src/SqlBeaver/VSCommandTable.vsct)
  define os comandos e atalhos do pacote.
- [SqlBeaverCompletionSource.cs](../src/SqlBeaver/Completion/SqlBeaverCompletionSource.cs)
  exporta o provedor de autocomplete via MEF. Os componentes de `Editing/`
  conectam os comandos de edição, as marcações de sintaxe e lint e o hover ao editor.
- [Program.cs do instalador](../installer/SqlBeaver.Installer/Program.cs) é um
  executável separado que baixa e instala o VSIX. O código da extensão roda dentro do SSMS.

## Fluxo de dados e módulos

| Módulo | Responsabilidade |
| --- | --- |
| `Connection/`, `Metadata/`, `Completion/` | Obtêm a conexão ativa, consultam os catálogos do SQL Server em segundo plano e compõem sugestões a partir do cache por servidor e banco. |
| `Analysis/`, `Linting/`, `Formatting/`, `Refactoring/` | Analisam o texto e o escopo no cursor, aplicam regras de lint e calculam edições. A formatação e o lint usam o AST do Microsoft ScriptDom. |
| `Scripting/`, `Grid/`, `Navigation/` | Geram T-SQL a partir de metadados ou linhas selecionadas, exportam a grid com Open XML e abrem definições e referências no editor. |
| `Guard/`, `Environments/`, `Session/`, `Usage/`, `Snippets/` | Aplicam regras de ambiente e confirmação, gravam histórico e snapshots, classificam sugestões por uso e expandem snippets. As configurações e os dados locais ficam em `%LOCALAPPDATA%\SqlBeaver`. |
| `Ai/` | Prepara prompts com contexto de schema e consulta o provedor escolhido quando a geração é acionada. Usa HTTP e protege a chave de API local com DPAPI. |

## Build e execução

[`SqlBeaver.slnx`](../SqlBeaver.slnx) lista a extensão e os testes xUnit, ambos
com destino ao .NET Framework 4.8. Os testes também referenciam o instalador.
`dotnet build` compila a DLL e executa os analisadores estáticos. O MSBuild
completo também compila o VSCT e grava `dist\SqlBeaver.vsix`. O build Release
do projeto do instalador gera o `SqlBeaver-Setup.exe` para distribuição.

Para executar a extensão, instale o VSIX no SSMS e abra uma janela de consulta.
Os testes exercitam a lógica fora do host, com metadados falsos e respostas
sintéticas dos provedores. Veja os comandos no [guia de contribuição](../CONTRIBUTING.md).
Os registros em `superpowers/` descrevem decisões das primeiras versões.
