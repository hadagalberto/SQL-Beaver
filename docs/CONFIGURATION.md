# Configuração local

Os caminhos abaixo são relativos a `%LOCALAPPDATA%\SqlBeaver`. Use as telas
do SQL Beaver no SSMS para salvar as alterações. Ao editar um arquivo
manualmente, reinicie o SSMS para que os caches sejam recarregados.

## Ambientes

Em `environments.json`, `environments` contém as regras em ordem de prioridade.
`servers` e `databases` são listas de globs que ignoram maiúsculas e minúsculas.
Cada `*` aceita zero ou mais caracteres e `?` aceita um caractere. Uma lista
omitida, nula ou vazia aceita qualquer valor. `confirmExecute` ativa a
confirmação de toda execução para a primeira regra que casar.

<!-- sample: environments -->
```json
{
  "environments": [
    { "name": "Produção", "color": "#C0392B", "servers": ["prod-*"], "databases": ["Sales?"], "confirmExecute": true }
  ]
}
```

## Snippets

Em `snippets.json`, cada item de `snippets` tem `shortcut`, `title`,
`expansion` e `description`. Atalhos são comparados sem distinguir maiúsculas
e minúsculas. Um atalho de usuário pode substituir um atalho embutido. Na
expansão, `${1:valor}$` fornece o texto inicial do campo 1 e `$0$` marca a
posição final do cursor. Use **Tab** para avançar e **Shift+Tab** para voltar.

<!-- sample: snippets -->
```json
{
  "snippets": [
    { "shortcut": "oneval", "title": "Selecionar valor", "description": "Seleciona um valor de exemplo", "expansion": "SELECT ${1:1}$;$0$" }
  ]
}
```

## Lint

`lint.json` contém `disabledRules`. Por padrão a lista está vazia e todas as
regras estão ativas. Os identificadores são comparados sem distinguir
maiúsculas e minúsculas. O exemplo deixa as demais regras ativas.

<!-- sample: lint -->
```json
{ "disabledRules": ["select-star"] }
```

## Estilos de formatação

Cada `formats\<nome>.json` contém um estilo. `formatstyle.json` guarda o nome
ativo no campo `active`. Se a pasta `formats` ainda não existir, o SQL Beaver
usa o `format.json` legado para inicializar `Padrao.json`. Campos omitidos
usam os padrões do formatador.

`keywordCasing` aceita `uppercase` (padrão), `lowercase` ou `none` (o ScriptDom
aplica PascalCase). `indentationSize` é um inteiro com padrão `4`.

| Opções booleanas | Padrão |
| --- | --- |
| `includeSemicolons`, `newLineBeforeFromClause`, `newLineBeforeWhereClause`, `newLineBeforeGroupByClause`, `newLineBeforeOrderByClause`, `newLineBeforeHavingClause`, `newLineBeforeJoinClause`, `multilineSelectElementsList`, `multilineInsertSourcesList` | `true` |
| `alignClauseBodies`, `asKeywordOnOwnLine`, `indentSetClause`, `newLineBeforeOpenParenthesisInMultilineList`, `newLineBeforeCloseParenthesisInMultilineList`, `multilineWherePredicatesList`, `multilineViewColumnsList` | `false` |

<!-- sample: format -->
```json
{ "keywordCasing": "lowercase", "indentationSize": 2, "newLineBeforeFromClause": false }
```

## IA e sessão

`ai.json` contém `provider` (`anthropic`, `openai`, `gemini` ou `openrouter`),
`model` (vazio usa o padrão do provedor), `schemaScope` (`scope`, `none` ou
`all`), `autoGenerateOnEnter` (strings `"true"` ou `"false"`, ligado por
padrão) e `keyProtected`. Defina a chave no diálogo de IA, que grava o blob
protegido por DPAPI em `keyProtected`.

O exemplo usa o modelo padrão do OpenRouter, desativa a geração por Enter e
exclui metadados de schema. Para usar a IA, salve uma chave no diálogo depois.

<!-- sample: ai -->
```json
{ "provider": "openrouter", "model": "", "schemaScope": "none", "autoGenerateOnEnter": "false", "keyProtected": null }
```

`session-settings.json` contém o booleano `restoreOnStartup`. A restauração
inicia ligada quando o arquivo ainda não existe. O menu de contexto do editor
permite alterná-la. Histórico e cópias de recuperação ficam em `history\`,
`sessions\` e `lastsession\` e podem conter o texto SQL original.
