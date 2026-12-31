# The website and wiki

Address: **https://skellyvamps.github.io/GraveShift/** (works once you have done step 1).

The website is made from this repository. It has two kinds of pages:

| Pages | Where they come from | How to change them |
|---|---|---|
| **Our own pages**: the front page and everything under "Start here" | `Website/src/content/docs/` | Edit them in the browser, see step 2 |
| **Guidebook** and **Reference** (jobs, game modes, changelog, credits) | Made from the game's own files each time the website is built | Change the game's file. The game and the website both get it |

The tables "What each job needs" and "What your job starts with" on our pages about standing points and skills are made from the game's files too: the
line `<JobTable ... />` stands for the table. **Other numbers on our own pages are written by hand**, such as the limits for giving points, the exam rules,
the number of lessons and the times. If you change one of those in the game, change it on the page as well.

Every change on `master` that touches these files puts a new version of the website online by itself. That takes a few minutes.

## 1. Switch it on (once)

Do this after the website's files are on `master`.

1. Open the repository on GitHub and go to **Settings**, then **Pages** in the list on the left.
2. Under **Build and deployment**, set **Source** to **GitHub Actions**. There is nothing to save, and nothing else to choose.
3. Go to the **Actions** tab, click **GraveShift website** on the left, then **Run workflow**, and choose `master`.
4. When both steps have a green tick, open the address above.

If the workflow ran before you switched Pages on, its last step ("Put it online") failed. That's expected and does no harm: step 3 repeats it.

## 2. Edit a page

1. Open the page on the website and click **Edit page** at the bottom. GitHub opens the file. You have to be signed in.
2. Change the text. The **Preview** tab shows roughly how it will look.
3. Click **Commit changes...**. Write in a few words what you changed.
4. Choose one:
   - **Commit directly to the `master` branch:** it goes online by itself in a few minutes.
   - **Create a new branch and start a pull request:** it is checked first, and goes online when you merge it. Better for bigger changes.

Pull before you go on working on your own computer, because `master` has changed.

At the top of each file, between the two `---` lines, are its title and its description (that one shows up in search engines). Keep both.
Links to our own pages begin with `/GraveShift/` and end with `/`, for example `[How to join](/GraveShift/join/)`.

The front page is `index.mdx`. It has a few more signs in it than the others (`<div ...>`, `<GuideLink ...>`). Change the words between them and
leave the signs and the empty lines around them alone.

## 3. Add a page

1. Open [`Website/src/content/docs`](https://github.com/SkellyVamps/GraveShift/tree/master/Website/src/content/docs) on GitHub.
2. Click **Add file**, then **Create new file**.
3. The file name becomes the address. Use small letters and hyphens, and end with `.md`: `lost-and-found.md` becomes `/GraveShift/lost-and-found/`.
4. Begin the file like this, and write below it:

   ```
   ---
   title: Lost and found
   description: What to do when your things are gone.
   ---

   Your text. Leave an empty line between paragraphs.

   ## A heading
   ```

5. Commit it as in step 2.

The page appears in the menu under "Start here", after the ones we already have. To put it in another place, add its name to the list
`startHere` in `Website/astro.config.mjs`.

**A picture:** put it into `Website/public/pictures/` (**Add file**, **Upload files**) and write
`![What it shows](/GraveShift/pictures/my-picture.png)`. Only use pictures that are ours or that we may use, and say on the page who made them.

## 4. Suggestions from other people

Everybody sees the **Edit page** link. People who can't write to our repository get a copy of their own from GitHub, and what they change there
reaches you as a **pull request**:

1. GitHub tells you about it. You also find it under the **Pull requests** tab.
2. The **Files changed** tab shows what was there before (red) and what they want instead (green).
3. For somebody's first suggestion, GitHub may show **Approve and run workflows**. Look at the changed files first: a suggestion for the wiki
   only changes files in `Website/src/content/docs/`, or a guidebook file in `Resources/ServerInfo/`. If it changes anything else, for example in
   `.github/`, don't click it, and ask.
4. "GraveShift website / Build and check" gets a green tick if the website can be built with it and all links in it work.
5. **Merge pull request** accepts it, and it goes online by itself. If you'd like something changed, write a comment. **Close pull request** says no.

Nothing that others suggest is online before you merge it.

## 5. When something goes wrong

If the build fails, **the old website stays online**. In the **Actions** tab, open the run with the red cross and click the red step:

| Red step | What it means |
|---|---|
| Write the guidebook pages from the game's files | Something in a guidebook file or prototype can't be understood. The message names it |
| Build the website | Mostly a mistake in the `---` part at the top of a page |
| Look for links that lead nowhere | A link, a picture or a heading that a link jumps to doesn't exist. It lists each one and the page it is on. After a guidebook page got a new name, links to it need the new one |
| Put it online | Pages isn't switched on (step 1), or GitHub has a problem. Try **Re-run failed jobs** |

To go back to an earlier version, revert the change on GitHub: open its pull request and click **Revert**. The website follows.

## 6. An address of our own, later

You need a domain, which you rent from a registrar for some money every year. Then:

1. In **Settings**, **Pages**, enter it under **Custom domain**. GitHub shows what to set at the registrar. Wait until its check is green, then tick **Enforce HTTPS**.
2. In the repository, the address has to change in the same step, or pictures and links break: `site` and `base` in `Website/astro.config.mjs`,
   the same two in `Website/tools/check_links.py`, the `/GraveShift/` that every link begins with, also in the scripts in `Website/tools/`. Ask for help
   with this one.

The old address then leads to the new one by itself.

## 7. See it on your own computer

You need [Node.js](https://nodejs.org/) (version 24, or 22.23.4 and later) and [Python](https://www.python.org/) (3.13). In the folder `Website`:

```
pip install -r tools/requirements.txt
npm ci
python tools/build_content.py
npm run dev
```

Then open http://localhost:4321/GraveShift/. Changes to our own pages show up as soon as you save. The search only works in the finished website:

```
npm run build
python tools/check_links.py
npm run preview
```

You can leave out the two lines with Python. Then the site has no guidebook, and `check_links.py` reports the links to it.

After the logo has changed, `node scripts/make-pictures.mjs` makes the small icons and the picture that Discord shows with a link again.
The larger logo on the front page is drawn by `src/components/lettering.ts` and `Hero.astro`.

The folders `src/content/docs/guide`, `src/content/docs/reference`, `src/generated` and `public/generated` are written by the script and never committed.
