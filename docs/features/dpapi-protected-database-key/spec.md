# Feature: DPAPI-Protected Key and Encrypted Database Migration

## Status
Proposed for future specification-driven development.

## Summary
Replace the deterministic database key derived from the Windows user SID with a cryptographically random 256-bit key. Protect the key at rest with Windows DPAPI using `DataProtectionScope.CurrentUser`, and reuse it across application restarts for the same Windows user profile.

Replace the legacy `SQLitePCLRaw.bundle_e_sqlcipher` native bundle with the maintained SQLite3 Multiple Ciphers .NET bundle, `SQLite3MC.PCLRaw.bundle`. New databases must use SQLite3MC's AES-256-GCM cipher scheme with the AES-GCM-SIV algorithm and Argon2id key derivation. Existing databases must be migrated into that format; SQLCipher compatibility is needed only temporarily to read the current database format during migration, not as the application's ongoing encryption format.

The key is generated only when initializing a new database installation (or during the one-time migration described below). It must not be regenerated on every application launch; doing so would make existing databases unreadable.

## Problem Statement
`WindowsDatabaseKeyProvider` currently hashes the current Windows user SID with SHA-256 and uses the result as the database password. A SID is an identifier, not a secret, so this does not provide a suitably secret database key. The key is also deterministic and cannot be rotated independently of the Windows account.

The Infrastructure project currently references `SQLitePCLRaw.bundle_e_sqlcipher`, a legacy bundle, and derives its password from the Windows user SID. A SID is an identifier, not a secret. The replacement must protect a random key with DPAPI and use an authenticated encryption mode for the database. SQLite3MC supports both the current encrypted format and the legacy SQLCipher format, allowing the app to migrate existing data into the selected new format.

## User Story
As a user, I want my local database encrypted with an authenticated encryption scheme and its random key protected by Windows for my user profile, so that copying the database files does not reveal their contents and the application can reopen them after a restart.

## Scope
- Replace SID-based key derivation in `WindowsDatabaseKeyProvider`.
- Persist the DPAPI-protected key blob in the application's per-user local data directory.
- Load and unprotect the same key during later application starts.
- Migrate all existing application databases encrypted with the legacy SID-derived key and SQLCipher format to the new key and AES-256-GCM-SIV format.
- Replace `SQLitePCLRaw.bundle_e_sqlcipher` with `SQLite3MC.PCLRaw.bundle`, using `Microsoft.Data.Sqlite.Core` and only one SQLitePCLRaw bundle.
- Configure SQLite3MC explicitly for AES-256-GCM-SIV with Argon2id for all newly created databases.
- Use SQLCipher compatibility only in the migration path to read the existing database format; do not retain SQLCipher as the format for new or migrated databases.
- Fail closed if key retrieval or database migration fails.

This feature applies to every database currently encrypted through the existing `IDatabaseKeyProvider` and connection-factory registration. The same app-level key continues to be used for databases sharing that provider. The migration must enumerate and convert each such database before normal application services use them.

## Acceptance Criteria

### AC1: First-time key creation
- **Given** no protected key blob and no existing encrypted database are present
- **When** the database key provider is initialized
- **Then** it generates 32 cryptographically random bytes
- **And** protects those bytes with Windows DPAPI for the current user
- **And** persists only the protected blob before creating or opening the database
- **And** returns a stable Base64 representation of the generated key to the SQLite3MC connection factory.

### AC2: Key reuse across application launches
- **Given** a valid DPAPI-protected key blob exists
- **When** the same Windows user starts the application after a restart
- **Then** the application unprotects and reuses the stored key
- **And** it does not generate or rotate a key during normal startup
- **And** the existing database remains readable.

### AC3: Existing database migration
- **Given** one or more existing databases use the legacy SID-derived key and SQLCipher format, and no DPAPI-protected key exists
- **When** the application performs its first startup with this feature
- **Then** it creates a new random key, protects it with DPAPI, and records durable migration state before modifying any original database
- **And** it opens each source database using the legacy key and the confirmed SQLCipher compatibility settings
- **And** it copies the complete database contents into a staged database encrypted with AES-256-GCM-SIV and the new key
- **And** it verifies each staged database's integrity, schema, and expected data before activation
- **And** it preserves every original database until all migrated databases are verified and the new protected key is usable.

Migration must be crash-safe across all application databases. Normal application services and background jobs must not open databases while migration is in progress. On interruption, the next startup must resume or safely roll forward/restore from durable migration state without discarding original data or losing the only usable key.

### AC4: Invalid or unrecognized key state
- **Given** a database exists and its key blob is corrupt or cannot be unprotected for the current Windows user, or the database cannot be identified and opened with the legacy key during first-time migration
- **When** the application starts
- **Then** it must not silently generate a replacement key or create an empty database in place of the existing one
- **And** it must preserve the existing files and report an actionable error.

A missing key blob with a recognized legacy database is handled by AC3, not by generating a new key without migration.

### AC5: Windows user isolation
- **Given** the protected key blob was created for one Windows user profile
- **When** another Windows user attempts to open the database
- **Then** DPAPI unprotection fails and the database is not opened with a fallback key.

### AC6: Key confidentiality
- **Given** the application creates, loads, or uses the database key
- **When** diagnostics or errors are written
- **Then** neither the plaintext key nor a connection string containing it is logged.

### AC7: SQLite3MC cipher configuration
- **Given** the application opens a database
- **When** the configured SQLite native library is initialized
- **Then** the application verifies SQLite3MC is loaded (for example, by querying `sqlite3mc_version()`) before relying on database encryption
- **And** it configures the `aes256gcm` cipher with `algorithm=aes-256-gcm-siv` and `kdf=argon2id` before setting the key or executing database statements
- **And** it uses the documented Argon2id defaults (time cost 2, memory cost 19456 KiB, parallelism 1) unless a reviewed requirement changes them
- **And** it fails explicitly rather than silently continuing with an unencrypted SQLite build or a different cipher.

### AC8: Complete migration before use
- **Given** the migration journal indicates that any database is not yet activated and verified
- **When** the application starts
- **Then** the migration recovery process runs before UI data access, scheduled jobs, or other database consumers start
- **And** the application does not create replacement empty databases or permit writes to partially migrated data.

## Key Lifecycle and Storage Requirements
- Use a cryptographically secure random-number generator to create a 32-byte key.
- Protect and unprotect the key with DPAPI `CurrentUser` scope; do not use `LocalMachine` scope.
- Store only the DPAPI-protected blob, under the established per-user local application-data directory.
- Write the blob atomically so a crash cannot leave a partially written key file.
- Reuse a single stable key for the application's databases that currently share `IDatabaseKeyProvider`.
- Configure SQLite3MC explicitly for the `aes256gcm` cipher, `aes-256-gcm-siv` algorithm, and Argon2id; do not rely on compile-time defaults.
- Build connection strings using a supported SQLite3MC API and correctly escaped database paths and URI parameters.
- Do not derive the new key from a SID, machine name, PIN, passphrase, or other predictable value.
- Do not fall back to plaintext storage, the legacy SID-derived key, or a newly generated key when DPAPI operations fail, except as part of the explicit one-time legacy migration.
- Minimize plaintext key lifetime in memory and never include it in logs, telemetry, exception text, or diagnostic output.

## Migration and Recovery
- Legacy SQLCipher configuration and the SID-derived key are used only to read existing databases during the one-time migration; they are not used to create or retain the final database format.
- Migration must create a new staged database using the selected cipher and key, copy all schema objects and data, and verify it before replacing the old database. Do not assume that changing a password in-place also changes the cipher format.
- Identify every database using the shared key provider and migrate all of them as one startup maintenance operation.
- Persist a migration journal and the DPAPI-protected new key before modifying originals. Record per-database stage, verification, and activation progress durably.
- Keep each source database and any SQLite WAL/journal files intact until its staged copy has passed integrity and data validation. Use same-volume staged replacements or another crash-safe strategy.
- Do not delete rollback copies until every database is activated, reopened with the new key/configuration, and validated.
- If the key blob and the Windows user profile are both lost after migration, the database may be unrecoverable. Document that backups must preserve the database and its DPAPI-protected key under the same recoverable Windows profile; never back up a plaintext key.

## Out of Scope
- Adding an application PIN, passkey, or Windows Hello prompt.
- Keeping SQLCipher compatibility as the normal format for new or migrated databases.
- Replacing or migrating the separate `IEncryptionService` used for encrypted settings.
- Protecting data from malware running as the signed-in user or from plaintext already loaded in application memory.
- Cloud key escrow or cross-user/cross-machine key recovery.

## Compatibility Constraints
- The current Infrastructure project targets .NET 9. SQLite3MC's .NET integration documents `Microsoft.Data.Sqlite`'s `Password` connection-string property as working with .NET 10; behavior on earlier targets must not be assumed.
- Before implementation, upgrade the affected projects to .NET 10 or select and test a documented SQLite3MC keying API that works with the existing target framework.
- Verify the selected API, cipher options, migration workflow, and native bundle on the Windows MAUI target. Do not proceed with a configuration that only compiles but does not encrypt and authenticate database pages.

## Risks and Edge Cases
- A missing key blob beside an existing database must trigger the AC3 migration or a hard failure, never automatic database recreation.
- A different Windows user or unavailable user profile cannot unprotect the key.
- DPAPI protects key storage at rest but does not prevent same-user malware from requesting decryption while the user is signed in.
- A failure while copying or activating one of several databases must not leave the app using a mixed set of old and new formats.
- SQLite3MC defaults to a cipher other than the selected AES-GCM-SIV mode; failure to explicitly configure it can create files in a different format.
- The legacy source databases may require a particular SQLCipher compatibility version; establish it from the actual shipped native library before migration.
- SQLite3MC's password/key behavior depends on the target framework and native library version; validate it on Windows before migration.
- AES-GCM-SIV is selected for authenticated encryption and nonce-misuse resistance, not as an absolute claim that it is universally the "most secure" cipher. Keep cipher and KDF configuration versioned so future upgrades can migrate formats deliberately.

## Validation Requirements
- Unit tests: generate a key once, reuse it on subsequent calls, validate key length and Base64 representation, and reject invalid protected-key data.
- Windows integration tests: protect and unprotect across provider instances and process/application restarts under the same user profile; verify `sqlite3mc_version()` is available and the effective cipher/KDF settings match the specification.
- Isolation test: verify another Windows user cannot unprotect the key.
- Migration tests: convert representative databases from the existing SQLCipher format to AES-256-GCM-SIV; verify schema objects, records, indexes, triggers, and settings; simulate interruption before and during staging, verification, activation, and cleanup.
- Verify every database sharing the key provider is migrated and can be reopened after app restart; verify no source database or rollback copy is removed before successful activation.
- Failure tests: missing/corrupt key with an existing database, DPAPI failure, SQLite3MC unavailable, and failed staging/export/activation must all preserve existing data and fail explicitly.
- Verify that logs and thrown user-facing errors do not contain the plaintext key or password-bearing connection string.

## References
- [SQLite3 Multiple Ciphers .NET bindings and package usage](https://github.com/utelle/SQLite3MultipleCiphers-NuGet)
- [SQLite3MC AES-256-GCM cipher and algorithms](https://utelle.github.io/SQLite3MultipleCiphers/docs/ciphers/cipher_aes256gcm/)
- [SQLite3MC cipher configuration](https://utelle.github.io/SQLite3MultipleCiphers/docs/configuration/config_overview/)
- [SQLite3MC database rekey and encryption operations](https://utelle.github.io/SQLite3MultipleCiphers/docs/features/feat_rekey/)

## Existing Code Relevant to This Feature
- `src/TrackYourDay.Infrastructure/Persistence/WindowsDatabaseKeyProvider.cs`
- `src/TrackYourDay.Infrastructure/Persistence/SqlCipherConnectionFactory.cs`
- `src/TrackYourDay.Core/Persistence/IDatabaseKeyProvider.cs`
- `src/TrackYourDay.MAUI/ServiceRegistration/ExternalActivitiesServiceCollectionExtensions.cs`
- `src/TrackYourDay.Infrastructure/TrackYourDay.Infrastructure.csproj`
