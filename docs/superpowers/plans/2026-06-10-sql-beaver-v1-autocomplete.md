# SQL Beaver v1 ? Autocomplete de tabelas e schemas

Registro hist?rico do plano de implementa??o de 10 de junho de 2026.

A primeira vers?o integrou o autocomplete do SSMS 22 pelo MEF. O trabalho
introduziu o analisador de contexto SQL, a leitura ass?ncrona dos cat?logos
por conex?o ativa, o cache de metadados e o refresh manual. A separa??o
entre l?gica de texto e integra??o com o host permitiu testar o analisador
e o cache em xUnit. O empacotamento j? dependia do MSBuild completo.

A solu??o atual ? `SqlBeaver.slnx`. A leitura de cat?logos e as sugest?es
evolu?ram nas vers?es seguintes.

Para trabalhar no c?digo atual, use o [guia de contribui??o](../../../CONTRIBUTING.md)
e a [refer?ncia de configura??o](../../CONFIGURATION.md).

[Plano original no hist?rico do reposit?rio](https://github.com/hadagalberto/SQL-Beaver/blob/688460ece23bc746fed38088a16f562d226bcce0/docs/superpowers/plans/2026-06-10-sql-beaver-v1-autocomplete.md).
