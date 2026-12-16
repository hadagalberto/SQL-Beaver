# SQL Beaver v2a ? Colunas, JOIN por FK e aliases

Registro hist?rico do plano de implementa??o de 10 de junho de 2026.

A onda A ampliou o modelo de metadados com colunas e chaves estrangeiras,
incluindo chaves compostas. O analisador passou a considerar as tabelas
do statement sob o cursor. O provedor passou a sugerir colunas por alias,
a gerar aliases e a montar cl?usulas ON a partir dos pares de colunas
das FKs. Testes da l?gica pura cobriram a montagem dos metadados, o
escopo, o quoting e as sugest?es de JOIN.

Para trabalhar no c?digo atual, use o [guia de contribui??o](../../../CONTRIBUTING.md)
e a [refer?ncia de configura??o](../../CONFIGURATION.md).

[Plano original no hist?rico do reposit?rio](https://github.com/hadagalberto/SQL-Beaver/blob/688460ece23bc746fed38088a16f562d226bcce0/docs/superpowers/plans/2026-06-10-sql-beaver-v2a-colunas-fkjoin.md).
