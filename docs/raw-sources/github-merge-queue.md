- URL: https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/configuring-pull-request-merges/managing-a-merge-queue ;
  https://docs.github.com/en/pull-requests/collaborating-with-pull-requests/incorporating-changes-from-a-pull-request/merging-a-pull-request-with-a-merge-queue
- Read: 2026-12-21
- Licence: GitHub Docs content CC-BY-4.0 (github/docs repository); quoted for review
- Commit: n/a

- A queued PR is "grouped into a `merge_group` with the latest version of the `base_branch` as well as changes from
  pull requests ahead of it in the queue." Ordering is "first-in-first-out".
- On failure "the merge queue automatically removes pull request #1 from the merge queue", and recreates the
  temporary branch for the PR behind it "to only contain changes from the target branch and pull request #2".
- Temporary branches: `main/pr-N` in the examples; third-party CI must run on `gh-readonly-queue/{base_branch}`.
- Settings: merge method "merge, rebase, or squash"; build concurrency "between `1` and `100`"; min and max group size
  "between `1` and `100`" plus a wait time; "Only merge non-failing pull requests"; a status check timeout.
- "You **must** use the `merge_group` event to trigger your GitHub Actions workflow when a pull request is added to a
  merge queue", e.g. `on: pull_request: merge_group:`. Without it "The merge will fail."
- "A merge queue cannot be enabled with branch protection rules that use wildcard characters (`*`)".

Not stated on these pages: which plans and repository types (public/private, personal/organisation) can use a merge
queue. The "about merge queues" and "available rules for rulesets" pages returned HTTP 404; the plans page
(https://docs.github.com/en/get-started/learning-about-github/githubs-plans) does not mention merge queues.
