# The template conformance corpus

The cases in this folder are the shared conformance corpus for the `template`
group. They are the evidence behind
[`../docs/compatibility.md`](../docs/compatibility.md), and they are copied files
rather than a path into some other tree: a fixture this repository cannot
reference on a fresh checkout is a fixture that silently stops being checked.

| File | What it covers | Read by |
| --- | --- | --- |
| `text-template-v1.json` | the `text/template` grammar: actions, pipelines, control structures, variables, named templates, literals, map order, and the refusals | `Neotales.GoTemplate.Tests` |
| `html-template-v1.json` | the `html/template` context model: escaping per context, URL filtering, context through named templates, and the contexts refused | `Neotales.GoTemplate.Html.Tests` |
| `*-expected-cases.json` | the shape each corpus above is required to keep, so a case cannot be deleted from one | both of the test projects above |

Both are version 1 of the format. A new version is a new file, not an edit to
an existing one, so a case that changed is visible as a diff between two
versions rather than as an edit nobody can date.

## Where the cases come from

Each case records what the reference implementation did with one template and one
piece of data, and nothing else. A case is either an `output`, which is the text
the reference rendered, or a refusal, which is the diagnostic the reference
raised instead of rendering. The cases with an `output` were derived by running
the reference's own template engine, so they are statements about behaviour
rather than about a specification document: the grammar this group claims to
implement is a language surface, and a language surface is measured by running
it.

A case that the reference refused with is a statement about the reference's
policy, not about the engine underneath it. Those are marked as such, and the
`reference` column of the compatibility table says which rows are one and which
are the other.

## The shape of a case

| Field | Text corpus | HTML corpus | What it is |
| --- | --- | --- | --- |
| `name` | yes | yes | What the running test is named after, so a failure names the case. |
| `template` | yes | yes | The template source, verbatim. |
| `data` | yes | yes | The data, as JSON. |
| `output` | when the case expects a render | when the case expects a render | The expected text, verbatim. |
| `error` | the refusal message, when the case expects a refusal | the diagnostic name, when the case expects a refusal | The refusal. |
| `diagnostic` | the diagnostic name, when the case expects a refusal | not used | The refusal, as a code rather than a message. |
| `context` | not used | yes | The output context the case is about. |
| `intent` | not used | yes | The one sentence the case exists to state. |

## How a case is treated here

Every case is either asserted against the engine, named in a skip list with the
reason it cannot run, or named in a deviation list with what the engine does
instead. `EveryCaseInTheCorpusIsAccountedFor` in each test project fails when a
case is in none of them, so adding a case to this folder without deciding what it
means breaks the build rather than passing quietly.

That test is not enough on its own, and the reason is worth stating here because
it is the reason the next section exists. Every partition it compares is
computed *from* the corpus file: the rendered cases are the ones carrying an
output, the refused cases are the ones carrying an error. Delete a case from a
corpus and it leaves both sides of the comparison in the same edit, so the test
passes and the evidence that case carried is gone with nothing to notice. A check
that compares a thing against a value derived from that same thing is not a check.

## The expectation of a corpus's shape

Beside each corpus is a checked in expectation of what that corpus contains:

| File | Holds |
| --- | --- |
| `text-template-v1.expected-cases.json` | the 15 case names the text corpus is required to hold, and how each is treated |
| `html-template-v1.expected-cases.json` | the 21 case names the HTML corpus is required to hold, and how each is treated |

Nothing regenerates them, and nothing derives them from a corpus.
`TheCorpusIsTheShapeTheExpectationPins` in each test project compares the corpus
against the expectation beside it and fails when the two differ, so a case cannot
be added, removed, renamed or retyped without somebody editing the statement of
the claim in the same commit — and the diff on the expectation file is what a
reviewer reads to see the claim change rather than the corpus drifting under it.

The `expectation` of a case is one of `rendered`, `refused`, `skipped` or
`deviation`, which are the four ways a case is treated above. The file is a JSON
document with a `corpus` naming the file it describes, a `count`, and the cases
in ordinal name order:

```json
{
  "corpus": "html-template-v1.json",
  "count": 21,
  "cases": [
    { "case": "url_unsafe_scheme", "expectation": "rendered" },
    { "case": "xlink_url_unsafe_scheme", "expectation": "rendered" }
  ]
}
```

The field is `case` and not `name` because the compatibility table gate resolves
an evidence citation against the `name` fields it finds under a conformance path,
and a case is evidence only while the corpus itself carries it: a name that
survives in the expectation alone must not keep a table row looking evidenced.

The loader for each expectation refuses to return an empty one. A guard that
compares a corpus against nothing passes for every corpus, including one with
every case deleted from it, so an unreadable expectation stops the run instead.

A case whose expectation this implementation does not meet keeps the
reference's expectation. The corpus is not edited to agree with the code, because
a corpus that has been edited to agree with the code proves nothing about either.

## What is not in here

The Sprig function set. The string helpers the text corpus needs
(`default`, `quote`, `trim`, `lower`, `upper`, `contains`) are registered by the
test project rather than taken from `Neotales.Sprig`, which has not landed. When
it does, the corpus is where its cases belong, and a version 2 of the text corpus
is the place to put them.
