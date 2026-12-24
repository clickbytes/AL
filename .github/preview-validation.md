# Preview validation on GitHub Actions

GitHub-hosted runners cannot start jobs for this repository at present, so the build machine tests `main` and the open pull requests of this repository and posts each result as a commit status. [Tests](../tests/README.md#local-ci) describes them. `Repository checks` runs the release-tool and mockup suites on GitHub-hosted Windows when it is started by hand. It requires no private build input.

Before enabling `Preview candidate validation`, the owner must authorize the Core DLL for use on a GitHub-hosted runner. Configure the `preview-validation` environment with required reviewers, a deployment branch rule allowing only `main`, and the environment secret `APPROVED_CORE_DLL_HTTPS_URL`. Use a scoped HTTPS download URL for the pinned DLL. Keep the environment secret unset until these conditions are met.

Dispatch the workflow against `main` when its commit is ready to validate. The run builds the dispatch SHA, verifies the DLL and ModuleApps pins before managed builds, executes the managed programs in Debug and Release, stages the native app and lab, then creates an internal Preview ZIP. Retained evidence includes managed exit codes, file manifests, and the ZIP checksum. Job logs identify build failures. The internal package version and executable versions are recorded separately.

The ephemeral runner discards the binaries. To accept a distributable ZIP, run release packaging, native regression, lifecycle and interactive Windows acceptance against the retained candidate on the authorized lab machine. Record the ZIP hash and compare the app inventory with the intended candidate. GitHub validation alone leaves these gates open.
