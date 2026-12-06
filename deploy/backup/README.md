# Encrypted PostgreSQL backups

This adds a host-managed daily backup and an isolated restore-verification command. It deliberately does **not** embed AWS access keys, an age private key, or a bucket name in Git.

## What it does

- Runs `pg_dump -Fc` inside the existing PostgreSQL container for both the FamilyOS and Keycloak databases (configurable with `BACKUP_DATABASES`).
- Streams the dump through `age` directly to S3. Plaintext dumps are never written to the EC2 host.
- Uses S3 server-side AES-256 encryption in addition to client-side age encryption.
- Verifies each uploaded object with `head-object` and a non-zero content length.
- Writes a monthly copy on the first day of each month.
- Installs a persistent systemd timer for a daily run at 02:15 UTC, with up to 15 minutes of jitter.
- Provides a restore rehearsal that downloads, decrypts, and restores the archive into a separate temporary PostgreSQL container with no network access, then verifies the FamilyOS schema exists and removes the container.

## One-time AWS setup

1. Create a private S3 bucket in the AWS region you intend to use. Keep Block Public Access enabled.
2. Enable bucket versioning and default server-side encryption (SSE-S3 or stronger).
3. Attach an EC2 instance role to the FamilyOS host. Do not put AWS access keys in the repo or Portainer environment.
4. Give that role only the following access to the backup bucket:
   - `s3:ListBucket` on the bucket, restricted to `familyos/daily/*` and `familyos/monthly/*` prefixes.
   - `s3:GetObject`, `s3:PutObject`, `s3:AbortMultipartUpload`, and `s3:ListMultipartUploadParts` on `arn:aws:s3:::YOUR_BUCKET/familyos/*`.
   - No `s3:DeleteObject` permission is needed; S3 lifecycle performs expiry.
5. Apply the lifecycle policy from the repository (replace the bucket name):
   ```bash
   aws s3api put-bucket-lifecycle-configuration \
     --bucket YOUR_BUCKET \
     --lifecycle-configuration file://deploy/backup/s3-lifecycle.json
   ```
   It expires incomplete/staged uploads after 7 days, keeps daily backups for 35 days, and monthly copies for 400 days, including noncurrent versions.

## One-time age key setup

Install the host dependencies:

```bash
sudo apt-get update
sudo apt-get install -y age awscli
sudo install -d -m 700 /etc/familyos
sudo age-keygen -o /etc/familyos/backup.agekey
sudo chmod 600 /etc/familyos/backup.agekey
sudo age-keygen -y /etc/familyos/backup.agekey
```

Copy the printed `age1...` public recipient into `BACKUP_AGE_RECIPIENT`. Keep the private file `/etc/familyos/backup.agekey` off the server in a separate secure password manager or offline recovery location. If the private key is lost, encrypted backups cannot be restored.

## Configure and enable the schedule

Set these values in `deploy/familyos/.env` (or the equivalent host environment file):

- `BACKUP_POSTGRES_CONTAINER`: actual running PostgreSQL container name (default Compose name: `familyos-postgres-1`; verify with `docker ps`).
- `BACKUP_DATABASES`: comma-separated databases to protect; default `familyos,keycloak`.
- `BACKUP_S3_BUCKET`: private S3 bucket name.
- `BACKUP_AGE_RECIPIENT`: public age recipient.
- `AWS_REGION`: bucket region.

Then run:

```bash
sudo bash deploy/backup/install-backup-schedule.sh
```

The installer checks the container, age identity, AWS caller identity and configuration, performs an initial backup, and only then enables the daily systemd timer.

Useful commands:

```bash
systemctl list-timers familyos-backup.timer
sudo systemctl start familyos-backup.service
sudo journalctl -u familyos-backup.service --since today
```

## Rehearse a restore

Run this after the first successful backup and periodically thereafter:

```bash
sudo BACKUP_AGE_IDENTITY_FILE=/etc/familyos/backup.agekey \
  bash deploy/backup/restore-verify.sh familyos
sudo BACKUP_AGE_IDENTITY_FILE=/etc/familyos/backup.agekey \
  bash deploy/backup/restore-verify.sh keycloak
```

Optionally pass a specific object URI as the second argument:

```bash
sudo BACKUP_AGE_IDENTITY_FILE=/etc/familyos/backup.agekey \
  bash deploy/backup/restore-verify.sh familyos \
  s3://YOUR_BUCKET/familyos/daily/familyos/YYYYMMDDTHHMMSSZ.dump.age
```

The script restores the selected database into a disposable PostgreSQL 16 container on an isolated Docker network, verifies that the FamilyOS `familyos` schema or Keycloak `public` schema contains tables, reports elapsed time, and removes the temporary container. It does not modify the production database. Run it once for each configured database.

## Operational acceptance still required

- Configure the actual bucket, EC2 instance role, age key and systemd timer on the production host.
- Confirm a successful daily object upload and S3 lifecycle configuration.
- Run the isolated restore rehearsal and retain sanitized duration/table-count evidence.
- Separately rehearse a production recovery procedure, including restoring both the FamilyOS and Keycloak databases, DNS/proxy dependencies, and required application secrets.
- Set and approve RPO/RTO targets. The daily schedule implies a nominal maximum data-loss window of approximately 24 hours, but no RTO is claimed until a full recovery rehearsal is measured.

This automation is not considered production-ready merely because the scripts are merged. The production configuration and restore evidence are required before closing P0 #13.
