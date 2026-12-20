# SignPath setup

Code signing of releases via the SignPath Foundation (free for open source). The files here are templates;
SignPath keeps its configuration in its own web UI.

After the project was accepted by the SignPath Foundation:

1. SignPath: add the trusted build system **GitHub.com** to the organization and link it to the project.
2. SignPath: create the artifact configurations `exe` and `setup` from `artifact-configurations/*.xml`.
3. SignPath: create a signing policy (e.g. `release-signing`) with manual approval by the approvers listed in
   the README ("Code signing policy"), and an API token for a user with submitter rights on it.
4. GitHub repository > Settings > Secrets and variables > Actions:
   - secret `SIGNPATH_API_TOKEN`
   - variables `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT_SLUG`, `SIGNPATH_SIGNING_POLICY_SLUG`

Until all four are set, `.github/workflows/release.yml` skips the signing steps and publishes unsigned files.
