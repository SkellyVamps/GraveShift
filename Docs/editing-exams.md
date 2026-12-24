# How to edit the exams

Every exam is one plain text file. You can change its questions without touching any code.

## Where the files are

All in `Resources/Prototypes/_GraveShift/Merits/Exams/`:

| File | Exam | `id` | Who needs it |
|---|---|---|---|
| `command.yml` | Command exam | `Default` | Captain, Head of Personnel, station AI |
| `security.yml` | Security exam | `Security` | Head of Security |
| `engineering.yml` | Engineering exam | `Engineering` | Chief Engineer |
| `medical.yml` | Medical exam | `Medical` | Chief Medical Officer |
| `science.yml` | Science exam | `Science` | Research Director |
| `cargo.yml` | Cargo exam | `Cargo` | Quartermaster |

Open a file in a plain text editor (Notepad or VS Code, not Word).

## What one question looks like

Copy this, paste it under `questions:` next to the other questions, and change the texts:

```yaml
  - id: eng-my-new-question
    question: "What should you do before you open a live power cable?"
    right: "The right answer"
    wrong:
    - "First wrong answer"
    - "Second wrong answer"
    - "Third wrong answer"
```

The spaces at the start of the lines matter: two before `- id:`, four before `question:`, `right:`, `wrong:` and
each wrong answer. Put the right answer after `right:`. The game shuffles the four answers every time, so their order
in the file does not matter.

## Common changes

- **Reword** a question or answer: change the text between the quotation marks. Leave the `id` as it is.
- **Add** a question: paste the block above and give it a new `id`.
- **Remove** a question: delete its whole block, from its `- id:` line to its last wrong answer.
- **Reorder** questions: move whole blocks. The order makes no difference to players, who get a random draw.
- **Change how many questions one attempt asks**: change `questionsPerAttempt:` near the top (now 10).
- **Change how many right answers pass**: change `passMark:` (now 8).
- **Rename** an exam as players see it: change `name:` near the top. Do not change the `id:` near the top. Passes are
  stored under it, so changing it loses them.

Keep `questionsPerAttempt` no higher than the number of questions in the file, and `passMark` no higher than
`questionsPerAttempt`. If they are too high or below 1, the game does not crash: it asks as many questions as it can
and holds the pass mark between 1 and the number asked. The check below tells you about it.

Players may read the guidebook while they answer, so it is kinder if a new question is answered there.

You do not need to change the guidebook or the game's texts when you change these numbers: the Service Record shows
players the numbers from the file.

## Change which exam a job needs

Open `Resources/Prototypes/_GraveShift/Merits/rules.yml` and find the job under `gates:`.

```yaml
  - job: ChiefEngineer
    exam: Engineering
    points: { Engineering: 200 }
```

Change the word after `exam:` to the `id` of another exam, for example `exam: Security`. Capital letters count, and the
command exam's `id` is `Default`, not `Command`. Delete the `exam:` line to make the job ask for points only.

Two other things list who sits which exam and do not update themselves: the guidebook page
`Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml` (change its sentences by hand), and the
automatic tests, which may expect the present table. If a test fails after such a change, ask for the test to be
updated.

## Mistakes to avoid

- Put every question and answer in double quotation marks, as the existing ones are. Without them a colon or `#`
  inside the text can break or cut it.
- A double quotation mark inside a text must be written `\"`, for example `"The \"red\" button"`. A backslash must be
  written `\\`. Apostrophes and square brackets are fine as they are.
- Use spaces, never the Tab key.
- Every `id` must be different within its file. Players do not see them.
- Every question needs exactly three wrong answers, and the four answers must all be different. Capital letters alone
  do not make two answers different.
- Keep texts short enough for the window: an exam name up to 60 characters, a question up to 300, an answer up to 200.
  The tests report longer ones.
- Leave no spaces at the ends of lines, and end the file with exactly one line break, with no blank lines after it
  (VS Code can do this for you). The GitHub "Run Pre-Commit" check complains otherwise.

A broken question is left out of the exam. A broken file (for example a missing quotation mark or wrong indentation)
can lose the whole exam, **and then its jobs stop asking for any exam**. So always run the check before you use an
edited file.

## Check your changes

Run these in PowerShell from the main GraveShift folder.

First build the game:

```
dotnet build --configuration Release
```

Then the YAML linter. It should end with `No errors found`. A mistake in a question is reported with the file and line:

```
dotnet run --project Content.YAMLLinter --configuration Release --no-build
```

Then the test that reads every exam file. It takes a few minutes and names the file and question to fix:

```
dotnet test Content.IntegrationTests --configuration Release --no-build -- NUnit.ConsoleOut=0 NUnit.Where="test =~ MeritExamDataTest"
```

That is enough for changed questions, answers and numbers. If you changed which exam a job needs, run all exam tests
instead. They take about half an hour or more, so raise the test time limit first:

```
$env:GRAVESHIFT_TEST_TIME_LIMIT_MINUTES = '120'
dotnet test Content.IntegrationTests --configuration Release --no-build -- NUnit.ConsoleOut=0 NUnit.Where="test =~ Merit"
```

The linter does not check `questionsPerAttempt` and `passMark`; the tests do, and the server also writes a warning to
its log when it starts.

## Putting the change into the game

Editing the file does not change a server that is already running. Build and package the game again, put the new
version on the server and restart it. Players need the client files from the same build (with the usual launcher setup
they download them from the server when they connect).

## What happens to passes already earned

- A pass is kept for good. Rewording, adding or removing questions, or raising the pass mark, does not take it away.
- A pass belongs to the exam's `id`, not to a job. If you point a job at another exam, players need a pass of that
  other exam.
- Passes earned before there were department exams count as command exam passes.
- To give or clear one player's pass, use the admin console command `merits_exam <player> <pass|reset> [exam]`, for
  example `merits_exam SomeName reset Engineering`. Without an exam it means the command exam.

## Adding a whole new exam

Copy one of the files, give it a new file name, a new `id:` (64 characters at most) and a new `name:`, replace the
questions, and write that `id` after `exam:` for a job in `rules.yml`.
