# epubtranslate

A personal command-line tool that translates an ePub book into another
language and writes out a new ePub — using your own free
[Gemini](https://aistudio.google.com/apikey) API key.

It's built for **reading foreign-language ebooks in your own language**:
readable output, low cost, and reliable enough to get through a whole book
even under free-tier rate limits, without babysitting it or paying to redo
work.

## What it does

- Reads an ePub, translates the **visible text** of every content document
  (chapters plus the epub3 navigation / table of contents), and repackages a
  new ePub.
- **Preserves structure and assets**: chapters, file layout, images, CSS,
  fonts, and inline markup are left untouched — only text nodes are replaced.
- **Auto-detects** the source language; you only choose the target.
- **Resumable and cached**: every translated fragment is checkpointed to disk,
  keyed by its content. If you hit the daily free-tier quota, crash, or press
  `Ctrl+C`, just run the same command again — it skips everything already done
  and never re-spends quota on it.
- **Free-tier friendly**: paces requests under a requests-per-minute budget and
  backs off automatically on rate-limit (`429`) responses.
- **Pluggable backend**: translation sits behind an `ITranslator` interface, so
  other providers (OpenAI, Claude, DeepL, …) can be added later. Gemini ships
  first.

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download) (the runtime is .NET 8;
  the C# **language** is pinned to 8.0 per project convention).
- A Gemini API key — the free tier is enough. Get one at
  <https://aistudio.google.com/apikey>.

## Build

```bash
dotnet build -c Release
dotnet test          # 22 unit + integration tests
```

## Usage

Set your API key, then run the CLI.

**PowerShell (Windows)** — note there is no `export`; environment variables live
under the `$env:` drive, and the line continuation character is a backtick:

```powershell
$env:GEMINI_API_KEY = "your-key-here"

dotnet run --project src/EpubTranslator.Cli -- `
    --input book.epub --to French
```

`$env:` assignments last only for the current PowerShell session. To persist the
key for future sessions:

```powershell
[Environment]::SetEnvironmentVariable('GEMINI_API_KEY', 'your-key-here', 'User')
```

**bash / zsh (macOS, Linux)**:

```bash
export GEMINI_API_KEY=your-key-here

dotnet run --project src/EpubTranslator.Cli -- \
    --input book.epub --to French
```

Either way, you can skip the environment variable entirely and pass
`--api-key your-key-here` on the command line.

This writes `book.french.epub` next to the input.

### Options

| Option | Default | Description |
| --- | --- | --- |
| `-i, --input` | *(required)* | Source ePub file. |
| `-t, --to` | *(required)* | Target language name or code, e.g. `French` or `fr`. |
| `-f, --from` | auto-detect | Source language, if you want to force it. |
| `-o, --output` | `<input>.<to>.epub` | Output ePub path. |
| `--api-key` | `GEMINI_API_KEY` env var | Gemini API key. |
| `--model` | `gemini-3.5-flash-lite` | Gemini model id. See [Choosing a model](#choosing-a-model). |
| `--rpm` | `15` | Max requests/minute. `0` disables throttling. |
| `--cache` | `<output>.cache.json` | Checkpoint file that enables resuming. |
| `--max-chars` | `4000` | Max characters of source text per request. |
| `--max-items` | `80` | Max fragments per request. |
| `-v, --verbose` | off | Verbose logging. |

### Choosing a model

On the free tier the limit that matters for a whole book is **requests per day**,
not requests per minute. The two lines differ by more than an order of magnitude:

- **`flash-lite` models** — ~500 requests/day. Enough to translate a full novel
  in one sitting. This is the default and what you want.
- **full `flash` models** — ~20 requests/day. At the default `--max-chars 4000`
  that's roughly 80K characters, so a novel would take weeks of daily re-runs.
  The resume logic makes that survivable, but it isn't a good time.

Older models may also be unavailable to your key entirely: a retired model 404s
with *"no longer available to new users"*, and a model with no free-tier grant
returns a `429` reading `limit: 0` — which, despite being a rate-limit status,
never succeeds no matter how long you wait.

To see what your key can actually call, and at what quota:

**PowerShell (Windows)**:

```powershell
$uri = 'https://generativelanguage.googleapis.com/v1beta/models?pageSize=200'
(Invoke-RestMethod -Uri $uri -Headers @{ 'x-goog-api-key' = $env:GEMINI_API_KEY }).models.name
```

**bash / zsh (macOS, Linux)**:

```bash
curl -s -H "x-goog-api-key: $GEMINI_API_KEY" \
  "https://generativelanguage.googleapis.com/v1beta/models?pageSize=200" \
  | grep '"name"'
```

Per-model quotas are listed at <https://ai.dev/rate-limit>. Keep `--rpm` at or
below the chosen model's requests-per-minute limit (the default `15` matches the
`flash-lite` line).

### Resuming

The cache file (`<output>.cache.json` by default) is the resume point. Keep it
next to your run and re-invoke the **same command** to continue an interrupted
or rate-limited book. Delete it to force a fresh translation.

## How it works

```
book.epub ─▶ unzip ─▶ for each XHTML content doc:
                          parse DOM (AngleSharp)
                          collect visible text nodes (skip <script>/<style>)
                          translate cores in batches (cache-first)
                          reinsert, preserving surrounding whitespace & markup
                       ─▶ rewrite file
           ─▶ rezip (mimetype first, uncompressed) ─▶ book.<lang>.epub
```

Only the meaningful *core* of each text node is sent to the model; the original
leading/trailing whitespace is re-attached so spacing between inline elements
(`word <em>x</em> word`) is preserved. Fragments with no letters (numbers, pure
punctuation) are skipped to save quota.

## Project layout

- `src/EpubTranslator.Core` — ePub I/O, DOM text extraction, chunking,
  translation abstraction, Gemini backend, rate limiting, and the resumable
  cache.
- `src/EpubTranslator.Cli` — argument parsing and the `epubtranslate` entry
  point.
- `tests/EpubTranslator.Tests` — unit tests plus an end-to-end test that builds
  a real ePub, translates it with a fake backend, and verifies text is replaced
  while images and CSS are byte-for-byte preserved.

## Current limitations

- ePub2 `toc.ncx` navigation labels and OPF metadata (`dc:title`,
  `dc:language`) are left in the original language. Chapter text and the epub3
  nav document are translated. These are natural next enhancements.
- Fidelity target is "structure + readable text", not publishing-grade layout
  preservation.
