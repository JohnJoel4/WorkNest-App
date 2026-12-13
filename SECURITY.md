# Security

This repository is private and pre-release.

## Reporting a vulnerability
Report suspected vulnerabilities privately to the repository owner. Do not open public issues or include exploit details in pull requests.

## Practices
- No secrets in the repository; `.env` files are git-ignored and CI scans history for secrets.
- Dependencies are monitored by Dependabot and audited in CI.
- Authorization and tenant isolation are enforced server-side and covered by automated tests.
- Security-relevant design decisions are recorded in `docs/adr`.
- Latest audit, findings and known limitations: [docs/security-audit.md](docs/security-audit.md).
