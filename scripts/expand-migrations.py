#!/usr/bin/env python3
"""Expand gzip+base64 EF migrations into Infrastructure."""
from __future__ import annotations
import base64, gzip, json, pathlib, sys

ROOT = pathlib.Path(__file__).resolve().parents[1]
DEST = ROOT / "src" / "FamilyOS.Infrastructure" / "Persistence" / "Migrations"
BUNDLE = ROOT / "scripts" / "migrations.bundle.json"
PARTS = ROOT / "scripts" / "migrations"

NAMES = [
    "20261001190812_InitialCreate.cs",
    "20261001190812_InitialCreate.Designer.cs",
    "FamilyOsDbContextModelSnapshot.cs",
]

def load_b64(name: str) -> str | None:
    # Prefer split parts (smaller GitHub blobs)
    p0 = PARTS / f"{name}.gz.b64.part0"
    p1 = PARTS / f"{name}.gz.b64.part1"
    if p0.is_file() and p1.is_file():
        return p0.read_text(encoding="utf-8").strip() + p1.read_text(encoding="utf-8").strip()
    whole = PARTS / f"{name}.gz.b64"
    if whole.is_file():
        return whole.read_text(encoding="utf-8").strip()
    if BUNDLE.is_file():
        data = json.loads(BUNDLE.read_text(encoding="utf-8"))
        return data.get(name)
    return None


def patch_billing_snapshot(name: str, raw: bytes) -> bytes:
    if name != "FamilyOsDbContextModelSnapshot.cs":
        return raw
    text = raw.decode("utf-8")
    if "FamilyOS.Domain.Billing.GooglePlayPurchaseRecord" in text:
        return raw

    # The compressed snapshot predates the billing entities. Keep the source
    # snapshot reproducible by adding the same model metadata that DbContext uses.
    marker = "\n    }\n}"
    insert_at = text.rfind(marker)
    if insert_at < 0:
        raise ValueError("Could not locate the end of BuildModel in the EF snapshot.")

    billing_model = r"""
        modelBuilder.Entity("FamilyOS.Domain.Billing.GooglePlayPurchaseRecord", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<string>("BasePlanId").HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<DateTime>("CreatedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<byte[]>("EncryptedPurchaseToken").IsRequired().HasColumnType("bytea");
            b.Property<DateTime?>("ExpiresAtUtc").HasColumnType("timestamp with time zone");
            b.Property<Guid>("FamilyId").HasColumnType("uuid");
            b.Property<string>("OfferId").HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("OrderId").HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("ProductId").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("PurchaseState").IsRequired().HasMaxLength(40).HasColumnType("character varying(40)");
            b.Property<DateTime?>("PurchasedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<string>("PurchaseTokenHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<DateTime?>("LastVerifiedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<DateTime>("UpdatedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<Guid>("UserId").HasColumnType("uuid");
            b.HasKey("Id");
            b.HasIndex("FamilyId", "PurchaseState");
            b.HasIndex("PurchaseTokenHash").IsUnique();
            b.HasIndex("UserId");
            b.ToTable("GooglePlayPurchaseRecords", "familyos");
        });

        modelBuilder.Entity("FamilyOS.Domain.Billing.FamilyEntitlement", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<string>("EntitlementKey").IsRequired().HasMaxLength(100).HasColumnType("character varying(100)");
            b.Property<Guid>("FamilyId").HasColumnType("uuid");
            b.Property<string>("Status").IsRequired().HasMaxLength(30).HasColumnType("character varying(30)");
            b.Property<Guid?>("SourcePurchaseId").HasColumnType("uuid");
            b.Property<DateTime?>("ValidFromUtc").HasColumnType("timestamp with time zone");
            b.Property<DateTime?>("ValidUntilUtc").HasColumnType("timestamp with time zone");
            b.Property<DateTime>("UpdatedAtUtc").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("FamilyId", "EntitlementKey").IsUnique();
            b.HasIndex("SourcePurchaseId");
            b.ToTable("FamilyEntitlements", "familyos");
        });

        modelBuilder.Entity("FamilyOS.Domain.Billing.GooglePlayPurchaseRecord", b =>
        {
            b.HasOne("FamilyOS.Domain.Family.Family", null)
                .WithMany()
                .HasForeignKey("FamilyId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("FamilyOS.Domain.Family.User", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("FamilyOS.Domain.Billing.FamilyEntitlement", b =>
        {
            b.HasOne("FamilyOS.Domain.Billing.GooglePlayPurchaseRecord", null)
                .WithMany()
                .HasForeignKey("SourcePurchaseId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict);

            b.HasOne("FamilyOS.Domain.Family.Family", null)
                .WithMany()
                .HasForeignKey("FamilyId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict)
                .IsRequired();
        });
"""
    text = text[:insert_at] + billing_model + text[insert_at:]
    return text.encode("utf-8")

def patch_legal_acceptance_snapshot(name: str, raw: bytes) -> bytes:
    if name != "FamilyOsDbContextModelSnapshot.cs":
        return raw
    text = raw.decode("utf-8")
    if "FamilyOS.Domain.Legal.LegalAgreementAcceptance" in text:
        return raw
    marker = "\n    }\n}"
    insert_at = text.rfind(marker)
    if insert_at < 0:
        raise ValueError("Could not locate the end of BuildModel in the EF snapshot.")
    legal_model = r"""
        modelBuilder.Entity("FamilyOS.Domain.Legal.LegalAgreementAcceptance", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<DateTime>("AcceptedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<string>("AcceptableUsePolicyVersion").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("AcceptanceMethod").IsRequired().HasMaxLength(40).HasColumnType("character varying(40)");
            b.Property<string>("AppVersion").IsRequired().HasMaxLength(40).HasColumnType("character varying(40)");
            b.Property<string>("EndUserLicenseAgreementVersion").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<Guid?>("FamilyId").HasColumnType("uuid");
            b.Property<string>("PrivacyPolicyVersion").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("SubscriptionBillingTermsVersion").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("TermsVersion").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<Guid>("UserId").HasColumnType("uuid");
            b.HasKey("Id");
            b.HasIndex("FamilyId", "AcceptedAtUtc");
            b.HasIndex("UserId", "TermsVersion", "PrivacyPolicyVersion", "EndUserLicenseAgreementVersion", "SubscriptionBillingTermsVersion", "AcceptableUsePolicyVersion").IsUnique().HasDatabaseName("UX_LegalAcceptance_User_DocVersions");
            b.ToTable("LegalAgreementAcceptances", "familyos");
        });

        modelBuilder.Entity("FamilyOS.Domain.Legal.LegalAgreementAcceptance", b =>
        {
            b.HasOne("FamilyOS.Domain.Family.Family", null)
                .WithMany()
                .HasForeignKey("FamilyId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict);

            b.HasOne("FamilyOS.Domain.Family.User", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict)
                .IsRequired();
        });
"""
    text = text[:insert_at] + legal_model + text[insert_at:]
    return text.encode("utf-8")

def patch_referral_redemption_snapshot(name: str, raw: bytes) -> bytes:
    if name != "FamilyOsDbContextModelSnapshot.cs":
        return raw
    text = raw.decode("utf-8")
    if "FamilyOS.Domain.Billing.FamilyReferralRedemption" in text:
        return raw
    marker = "\\n    }\\n}"
    insert_at = text.rfind(marker)
    if insert_at < 0:
        raise ValueError("Could not locate the end of BuildModel in the EF snapshot.")
    referral_model = r"""
        modelBuilder.Entity("FamilyOS.Domain.Billing.FamilyReferralRedemption", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<string>("CodeHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("CodeName").IsRequired().HasMaxLength(50).HasColumnType("character varying(50)");
            b.Property<Guid>("FamilyId").HasColumnType("uuid");
            b.Property<DateTime>("RedeemedAtUtc").HasColumnType("timestamp with time zone");
            b.Property<Guid>("UserId").HasColumnType("uuid");
            b.HasKey("Id");
            b.HasIndex("FamilyId", "CodeHash").IsUnique().HasDatabaseName("UX_FamilyReferralRedemptions_Family_CodeHash");
            b.HasIndex("UserId", "RedeemedAtUtc");
            b.ToTable("FamilyReferralRedemptions", "familyos");
        });

        modelBuilder.Entity("FamilyOS.Domain.Billing.FamilyReferralRedemption", b =>
        {
            b.HasOne("FamilyOS.Domain.Family.Family", null)
                .WithMany()
                .HasForeignKey("FamilyId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict)
                .IsRequired();

            b.HasOne("FamilyOS.Domain.Family.User", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(Microsoft.EntityFrameworkCore.DeleteBehavior.Restrict)
                .IsRequired();
        });
"""
    text = text[:insert_at] + referral_model + text[insert_at:]
    return text.encode("utf-8")

def main() -> int:
    DEST.mkdir(parents=True, exist_ok=True)
    for name in NAMES:
        b64 = load_b64(name)
        if not b64:
            print(f"Missing migration payload for {name}", file=sys.stderr)
            return 1
        raw = gzip.decompress(base64.b64decode(b64))
        raw = patch_billing_snapshot(name, raw)
        raw = patch_legal_acceptance_snapshot(name, raw)
        raw = patch_referral_redemption_snapshot(name, raw)
        path = DEST / name
        path.write_bytes(raw)
        print(f"Wrote {path.relative_to(ROOT)} ({len(raw)} bytes)")
    return 0

if __name__ == "__main__":
    raise SystemExit(main())
