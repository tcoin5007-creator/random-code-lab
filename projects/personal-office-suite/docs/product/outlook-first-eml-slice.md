# Outlook Engine — first EML message slice

## Status

**Lifecycle:** PARTIAL. The first local message-file slice is under review in PR #25. It does not establish Outlook mailbox, Microsoft 365, Exchange or IMAP/SMTP interoperability.

**Implementation:** `src/PersonalOfficeSuite.Outlook/OutlookMessageService.cs`  
**Acceptance tests:** `tests/PersonalOfficeSuite.Outlook.Tests/Program.cs`  
**MIME parser:** `MimeKit.Core 5.2.1` (MIT; package version pinned in the project file)

## Delivered capability

- Create native RFC 5322 / MIME EML files from a typed message definition.
- Support one sender and bounded To, Cc and Bcc mailbox lists.
- Serialize Unicode subjects and display names.
- Create plain-text messages and multipart/alternative plain-text + HTML bodies.
- Add a bounded set of MIME attachments with explicit filename and content type.
- Reopen and inspect sender, recipients, subject, date, plain text, HTML and attachment metadata.
- Decode an attachment by index and return the original bytes.
- Bound message file size, recipient count, body size, MIME nesting, header length, address-group depth, attachment count, individual attachment size and total attachment bytes.
- Reject path-traversal/control-character attachment names, malformed mailbox addresses and header injection.
- Write to a same-directory temporary file and promote only after re-parsing and checking required envelope fields.
- Never execute message HTML, links, scripts, attachments or active content. HTML is returned as data; a future UI must sanitize it before rendering.

## Acceptance coverage

The executable suite covers:
1. EML creation and reopen/inspection.
2. Unicode subject round-trip.
3. Sender, To, Cc and Bcc round-trip.
4. Multipart plain-text and HTML alternatives.
5. Attachment name, media type and decoded-byte equality.
6. No-overwrite behavior and SHA-256 source preservation.
7. Negative and out-of-range attachment indexes.
8. Plain-text-only messages with no attachment.
9. Unsafe attachment path, malformed address, subject header injection and excess attachment-count rejection.
10. Empty/corrupt EML rejection and no partial destination artifacts after rejected creates.

The suite uses synthetic message fixtures only. It does not contact a mailbox provider or transmit any message.

## Explicitly not supported

- Outlook profile/account management, Microsoft 365/Exchange authentication, OAuth consent or token storage.
- IMAP/SMTP/POP transport, mailbox folder synchronization, server-side flags, categories and retention.
- Search/index, rules, focused inbox, spam/phishing classification or malware scanning.
- Calendar, recurrence, meeting invitations/availability, contacts, tasks and reminders.
- S/MIME signing/encryption, DKIM/DMARC verification, TNEF/MSG/PST import/export or provider-specific MAPI extensions.
- Message conversation threading, draft lifecycle, signatures/templates, rich editor, read receipts, shared mailboxes/delegation or co-authoring.
- UI, accessibility, offline cache, synchronization, conflict resolution or production data encryption.

The .NET engine uses the MimeKit.Core 5.2.1 MIT package for MIME parsing/serialization. No cryptography add-on package is included in this slice; cryptographic mail workflows require a separate threat model and explicit certificate/key lifecycle design.

## Compatibility and release boundary

This slice targets RFC 5322-style message envelopes and MIME body/attachment semantics using the pinned MimeKit version. EML is a message-file interchange format, not the Outlook mailbox database or a Microsoft Graph/Exchange API. Reopening a message with MimeKit proves the library's own round-trip contract; provider interop must be added through independent reference fixtures and an explicit compatibility matrix.

All future HTML rendering must use a sanitizer and a restrictive external-resource policy. Attachments must remain inert by default, be content-inspected before any downstream use, and be written only through safe destination APIs.

## Next Outlook delivery gates

- Add golden EML fixtures from independent mail clients and compare normalized headers/body/attachments.
- Add robust attachment extraction to a caller-selected safe directory, hash reports and quota enforcement.
- Add folder/mailbox domain models and local persistence with version history.
- Add search, thread grouping, flags/categories, drafts and rules as independent feature slices.
- Add account/provider abstractions and revocable OAuth2/PKCE integration only after explicit connector setup and a permissions review.
- Add IMAP/SMTP adapters with TLS, certificate validation, retry/idempotency and provider capability negotiation.
- Add ICS/vCard/calendar/contact/task data models and interoperability fixtures.
- Add phishing/HTML/URL safety, attachment scanning integration points, S/MIME and encryption key lifecycle.
- Add UI, offline/sync and accessibility only after the domain and persistence contracts stabilize.

The Outlook Engine remains `partial` until its full feature catalog and applicable release gates are evidenced.
