- URL: https://docs.github.com/en/site-policy/github-terms/github-terms-of-service ;
  https://docs.github.com/en/actions/concepts/security/github_token ;
  https://docs.github.com/en/authentication/connecting-to-github-with-ssh/managing-deploy-keys ;
  https://docs.github.com/en/actions/tutorials/store-and-share-data ;
  https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-commands
- Read: 2026-12-23
- Licence: GitHub Docs content is CC-BY-4.0 (github/docs repository)
- Commit: n/a

## Excerpts (verbatim)

Terms of service, account requirements:
> A machine account is an Account set up by an individual human who accepts the Terms on behalf of the Account, provides a
> valid email address, and is responsible for its actions. A machine account is used exclusively for performing automated
> tasks. [...] You may maintain no more than one free machine account in addition to your free Personal Account.

`GITHUB_TOKEN`:
> The token's permissions are limited to the repository that contains your workflow.

Deploy keys:
> Deploy keys only grant access to a single repository.

> Deploy keys are read-only by default, but you can give them write access when adding them to a repository.

Artifacts:
> Every time the upload-artifact action is used it returns an output called `digest`. This is a SHA256 digest of the
> Artifact you uploaded during a workflow run.

> If the digest does not match, the run will display a warning in the UI and in the job logs.

So a mismatch alone doesn't stop the job.

Workflow commands:
> Masking a value prevents a string or variable from being printed in the log.
