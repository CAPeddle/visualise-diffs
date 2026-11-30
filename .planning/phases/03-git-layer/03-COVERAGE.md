# API Coverage — Azure DevOps REST (Git pull requests)

> Full coverage by default. Opt-outs are explicit, reasoned decisions.

Phase 03 touches Azure DevOps in one place: `AdoPullRequestClient.GetPullRequest` (03-09), a single
read-only `GET {collection}{project}/_apis/git/repositories/{repo}/pullrequests/{id}?api-version=7.1`
that reads `isDraft` and `forkSource` so draft and fork PRs are skipped (R-04, D-22). Everything else
in the PR surface is out of this phase. The tool computes the diff from local git, and posting is
Phase 8's work. The Privacy constraint also bars it without explicit PO approval.

| capability | decision | reason |
|---|---|---|
| Pull Requests - Get Pull Request By Id (read isDraft, forkSource) | INTEGRATE | |
| Pull Requests - Create / Update (status, title, draft flag, autocomplete) | OPT-OUT | explicitly out of scope: vdiff never changes a PR (R-27, 03-09 MUST NOT post/update/delete) |
| Pull Request Votes / Reviewers | OPT-OUT | explicitly out of scope: vdiff must never block or approve a PR (R-27) |
| Pull Request Statuses (create/update) | OPT-OUT | explicitly out of scope: no write to ADO in this phase; never block a PR (R-27) |
| Pull Request Threads / Comments - Get | OPT-OUT | not needed yet: the sticky-thread lookup belongs to Phase 8 |
| Pull Request Threads / Comments - Create / Update / Delete | OPT-OUT | not needed yet: posting is Phase 8 and needs explicit PO approval (Privacy constraint) |
| Pull Request Iterations / Iteration Changes | OPT-OUT | not needed: the changed-file set comes from local git diff-tree (03-04), not ADO |
| Pull Request Commits / Work Items / Labels | OPT-OUT | not needed: no use for commit lists, work items or labels in the class-diagram model |
| Git Commits / Diffs / Items / Blobs REST | OPT-OUT | not needed: trees and blobs are read from the local object store; the tool must not contact a remote (03-06) |
| Build / Pipeline REST (Build.Reason, run metadata) | OPT-OUT | not needed: build context arrives as pipeline variables (PrContext); Build.Reason gating is Phase 9 |
| Attachments / artifact upload REST | OPT-OUT | not needed yet: the HTML report is published as a pipeline artifact by the Phase 9 YAML, not by vdiff |
