# SQL Beaver v2a — Colunas, JOIN por FK e aliases

Registro histórico do plano de implementação de 10 de junho de 2026.

A onda A ampliou o modelo de metadados com colunas e chaves estrangeiras,
incluindo chaves compostas. O analisador passou a considerar as tabelas
do statement sob o cursor. O provedor passou a sugerir colunas por alias,
a gerar aliases e a montar cláusulas ON a partir dos pares de colunas
das FKs. Testes da lógica pura cobriram a montagem dos metadados, o
escopo, o quoting e as sugestões de JOIN.

Para trabalhar no código atual, use o [guia de contribuição](../../../CONTRIBUTING.md)
e a [referência de configuração](../../CONFIGURATION.md).

[Plano original no histórico do repositório](https://github.com/hadagalberto/SQL-Beaver/blob/688460ece23bc746fed38088a16f562d226bcce0/docs/superpowers/plans/2026-06-10-sql-beaver-v2a-colunas-fkjoin.md).
