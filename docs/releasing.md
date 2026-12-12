# Releasing

Releases are made by pushing a version tag. The Publish workflow takes the version from the tag,
builds and tests the solution, publishes and runs a test app with native AOT, checks that the `Railway`
package ships the analyzers, and pushes `Railway`, `Railway.AspNetCore`, `Railway.AspNetCore.Components`, `Railway.AspNetCore.OpenApi` and `Railway.Http` to GitHub
Packages.

```bash
git tag v0.1.0
git push origin v0.1.0
```

- The version is the tag without the `v`, so `v0.2.0-preview.1` publishes `0.2.0-preview.1`.
- Publishing uses the workflow's own `GITHUB_TOKEN`; no secret is needed.
- A version that already exists is skipped, not overwritten: publish a new version instead.

## Building locally

```bash
dotnet build Railway.slnx
dotnet test Railway.slnx
```

The solution includes the [contacts sample](../samples/Railway.Samples.Contacts), which builds with
warnings as errors: a warning there means the documented usage drifted from the library.
