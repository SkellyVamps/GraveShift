# Signing releases: setup for the owner

About 15 minutes, once. **You can make releases before you have done this.** They are normal releases that you install with Reinstall, as always. Only automatic updates need the signature. How to make one: see "Making a release".

**What it is for.** With a private key, GitHub signs each release. With the matching public key, the server sees that the release really came from us. The private key is a secret, like a password.
The public key is not: everybody may see it.

**The private key never goes** into a chat, an e-mail, a screenshot, the project's folder or a log. Nobody from the team, and no assistant, will ever ask for it.

Do the steps in this order. Once the public key is in the project (step 4), a release without a valid signature is no longer possible.

## 1. Make the two keys

**Windows** (PowerShell; the program comes with Git for Windows). First this:

```powershell
$openssl = "$env:ProgramFiles\Git\usr\bin\openssl.exe"
Test-Path $openssl
```

If it says `False`, Git is not there or in another folder. Install Git for Windows for all users (git-scm.com), or tell us. If it says `True`:

```powershell
mkdir $HOME\graveshift-key
cd $HOME\graveshift-key
& $openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out private.pem
& $openssl pkey -in private.pem -pubout -out public.pem
dir
```

**Linux:**

```bash
mkdir -m 700 ~/graveshift-key
cd ~/graveshift-key
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out private.pem
openssl pkey -in private.pem -pubout -out public.pem
ls -l
```

The last line must list two files, neither of them empty. `private.pem` is the secret. `public.pem` is for us.

## 2. Make the environment "release" on GitHub

In the repository: **Settings**, **Environments**, **New environment**. Name: `release`, then **Configure environment**.

1. Tick **Required reviewers**, enter yourself, **Save protection rules**.
2. Leave **Prevent self-review** off. You start the release and approve it yourself, so otherwise you could never approve.
3. Untick **Allow administrators to bypass configured protection rules**, and save.
4. Under **Deployment branches and tags** choose **Selected branches and tags** and add two: `claude/practical-ritchie-wt9twk`, from which you make releases now, and `master` for later.

Without a reviewer no signed release is made: the workflow looks whether step 1 is really saved.

## 3. Put the private key there

On the same page, under **Environment secrets**, click **Add environment secret**.

- Name: `RELEASE_SIGNING_KEY`
- Value: everything in `private.pem`, with the lines `-----BEGIN PRIVATE KEY-----` and `-----END PRIVATE KEY-----`.
  This copies it without showing it on the screen: `Get-Content private.pem -Raw | Set-Clipboard` (Windows).

It must be an **environment** secret, not one under "Secrets and variables". Otherwise your click would not protect it, and the workflow refuses to go on.

Then save `private.pem` in your password manager and delete the file and the trash. On Windows also empty the clipboard list (Windows key + V, **Clear all**).

## 4. Give us the public key

Send us the contents of `public.pem`; the chat is fine for this one. We put it into the project, and from then on every release is signed. After that:

- The next release is the first one that automatic updates can install.
- You get a new install script for the egg with this key in it. **It needs two more changes at the same time**, or the server will not start: the start command becomes `bash start.sh` instead of `./Robust.Server`,
  and the field **Release** needs the full name, for example `graveshift-41`. `latest` doesn't work any more. Back up the database first. We send you the steps for that day; until then leave the egg as it is.
- The branch `master` still has the old workflow, which knows nothing of the key. Tell us when we may bring it up to date. Until then take care to choose the right branch, see below.

## 5. Switch on immutable releases

**Settings**, **General**, section **Releases**: tick **Enable release immutability**. Files of a published release can't be exchanged any more, not even by somebody who gets into the account. It counts for releases made afterwards.

Also switch on two-factor sign-in for your GitHub account, if it isn't on yet.

## Making a release

1. **Actions**, **GraveShift release**, **Run workflow**. Under **Use workflow from** choose `claude/practical-ritchie-wt9twk`. **GitHub has `master` there at first, and that is the wrong one**: it would publish old code. Leave the rest as it is.
   Before the key is in the project, that is all: after a while the release is there.
2. When everything is built and tested, GitHub sends you a message. The run says **Waiting**. After a change to the update scripts this can take longer than usual, because they are tested first.
3. Open the run, **Review deployments**, tick **release**, **Approve and deploy**. Only approve a run that you started yourself. The page of the run says from which commit it was built, and which of the files that make releases have changed since the last one.
4. A few minutes later the release is there.

If you don't want it, choose **Reject**. Don't leave it waiting: the next release only starts when this one is approved or rejected. Only one can wait behind it: a third one cancels the second. The built files are kept for 7 days.

| What the run says | What to do |
|---|---|
| `RELEASE_SIGNING_KEY is missing` | Step 3. Then **Re-run failed jobs** |
| `is not a private key that can be read` | It was not copied completely. Step 3 again, then **Re-run failed jobs** |
| `doesn't belong to the public key in the project` | The two keys are not a pair. Send us the `public.pem` that was made together with this private key |
| `is in the wrong place` | The key lies under "Secrets and variables" for all workflows. Delete it there, make a new pair (steps 1, 3, 4) |
| `can't be read. Most likely it doesn't exist yet`, `asks nobody for approval` | Step 2, then start a new run |
| `is not allowed to deploy to release` | Step 2, point 4: this branch is not in the list. Was the wrong one chosen? |
| `is not a newer version`, `is already published` | A newer release came out in the meantime. Start a new run instead of an old one again |
| `this branch has no public key` | Almost always the wrong branch. Start again with the right one. The tick `without_signature` is only for going back to releases without a signature on purpose |
| `already a tag` | Somebody made this tag by hand. Don't publish; tell us |

In all these cases nothing was published.

## The key is lost

You can't see it on GitHub, but GitHub can go on signing with it. So nothing is urgent as long as the secret is there. Make a new pair when you have time:

1. Steps 1, 3 and 4 with a new pair. The new private key replaces the old one.
2. The running server only knows the old key and will not accept the next release by itself. So install that one by hand: paste the new install script into the egg, enter the tag of the new release, **Reinstall**. From then on it goes by itself again.

## The key was stolen, or you are not sure

1. Delete the secret `RELEASE_SIGNING_KEY` on GitHub. Reject every waiting run.
2. Set `watch = false` under `[graveshift.update]` in `server_config.toml` and restart. Tell staff not to approve any update.
3. Change your GitHub password and sign out all other devices (**Settings** of your account, **Sessions**).
4. Look through the list of releases. If there is one that you didn't make, don't install it, and tell us.
5. Then make a new pair, as under "The key is lost". The old key is worth nothing once the server runs a release with the new one.

With the key alone nobody can do anything to the server. They would also have to publish a release in our repository, and staff would have to approve it.
