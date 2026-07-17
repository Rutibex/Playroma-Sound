# Security policy

## Supported versions

Playroma Sound is currently pre-1.0. Security fixes are applied to the latest public release and the default development branch.

| Version | Supported |
| --- | --- |
| 0.8.x | Yes |
| Earlier development snapshots | No |

## Reporting a vulnerability

Do not report vulnerabilities in a public issue.

Use GitHub's **Report a vulnerability** feature from the repository Security tab when it is available. Otherwise, contact the repository owner privately through the contact method listed on their GitHub profile.

Include:

- the affected component and version;
- reproduction steps or a minimal proof of concept;
- the expected impact;
- relevant logs without personal or secret data;
- any suggested mitigation.

You should receive an acknowledgement after the maintainer can review the report. Please allow reasonable time for investigation and a coordinated fix before public disclosure.

## Security-sensitive areas

Particular care is required around project-file parsing, path handling, export destinations, plugin-like node registration, sample loading, untrusted JSON, and realtime buffer sizing. Applications embedding Playroma Sound should validate untrusted content and apply their own sandboxing and file-access policy.
