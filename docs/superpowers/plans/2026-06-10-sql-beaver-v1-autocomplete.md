# SQL Beaver v1 — Autocomplete de tabelas e schemas

Registro histórico do plano de implementação de 10 de junho de 2026.

A primeira versão integrou o autocomplete do SSMS 22 pelo MEF. O trabalho
introduziu o analisador de contexto SQL, a leitura assíncrona dos catálogos
por conexão ativa, o cache de metadados e o refresh manual. A separação
entre lógica de texto e integração com o host permitiu testar o analisador
e o cache em xUnit. O empacotamento já dependia do MSBuild completo.

A solução atual é `SqlBeaver.slnx`. A leitura de catálogos e as sugestões
evoluíram nas versões seguintes.

Para trabalhar no código atual, use o [guia de contribuição](../../../CONTRIBUTING.md)
e a [referência de configuração](../../CONFIGURATION.md).

[Plano original no histórico do repositório](https://github.com/hadagalberto/SQL-Beaver/blob/688460ece23bc746fed38088a16f562d226bcce0/docs/superpowers/plans/2026-06-10-sql-beaver-v1-autocomplete.md).
