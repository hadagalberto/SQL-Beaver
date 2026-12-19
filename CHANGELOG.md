# Changelog

## Unreleased

- O comentário do script MERGE gerado sem chave primária voltou a exibir "condição" em vez de "condi??o". Os planos e designs em `docs/superpowers` também recuperaram os acentos.
- Corrigida a documentação de autocomplete, IA, configuração, recuperação de sessão e instalação. O guia de contribuição reúne os comandos usados pela CI.
- O instalador rejeita argumentos desconhecidos ou conflitantes, encerra sem solicitar entrada nos modos explícitos e informa a etapa da falha no download. Os scripts de instalação e remoção retornam erros sem rastreamentos do PowerShell.
- Erros de IA orientam a verificar o modelo ou tentar novamente, conforme o status do provedor.
- Adicionados testes para os exemplos documentados, falhas do instalador e da remoção e casos de regressão das auditorias anteriores.
