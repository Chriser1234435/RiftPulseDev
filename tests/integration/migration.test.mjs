import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
const migrationFiles = ["0001_initial.sql", "0002_auth.sql", "0003_chat_foundation.sql", "0004_provider_oauth_states.sql", "0005_kick_pkce.sql", "0006_provider_events.sql", "0007_youtube_live_chat_cursor.sql", "0008_provider_settings.sql", "0009_device_credentials.sql", "0010_release_updates.sql", "0011_remove_kick_provider.sql", "0012_onboarding_preferences.sql", "0013_song_request_runtime.sql", "0014_song_request_downloaded_status.sql", "0015_daily_wheel.sql", "0016_audio_and_entitlements.sql", "0017_paddle_billing_and_passes.sql", "0018_song_request_blocklist.sql", "0019_daily_wheel_paddle_rewards.sql"];
const migrations = migrationFiles.map(name =>
  readFileSync(join(root, "migrations", name), "utf8")
);

test("application, authentication, chat, OAuth-state, and provider-event migrations apply cleanly to isolated SQLite", () => {
  const temp = mkdtempSync(join(tmpdir(), "riftpulse-schema-"));
  const dbPath = join(temp, "schema-test.sqlite");
  const db = new DatabaseSync(dbPath);
  try {
    db.exec("PRAGMA foreign_keys = ON");
    for (const sql of migrations) db.exec(sql);
    const tables = new Set(db.prepare("SELECT name FROM sqlite_master WHERE type='table'").all().map(row => row.name));
    const expected = [
      "accounts", "devices", "pairing_challenges", "provider_connections", "module_settings",
      "chat_commands", "song_requests", "integration_health", "idempotency_keys", "chat_messages", "provider_events",
      "user", "session", "account", "verification", "provider_oauth_states", "youtube_live_chat_cursors",
      "release_updates", "release_update_reads", "account_preferences", "daily_wheel_spins",
      "account_entitlements", "audio_settings", "audio_assets", "audio_storage_usage",
      "audio_global_storage_usage", "audio_monthly_usage", "audio_global_monthly_usage",
      "account_passes", "paddle_webhook_events", "paddle_subscription_state",
    ];
    for (const table of expected) assert.equal(tables.has(table), true, `missing table: ${table}`);
    const healthColumns = new Set(db.prepare("PRAGMA table_info(integration_health)").all().map(row => row.name));
    assert.equal(healthColumns.has("viewer_count_observed_at"), true);
    const wheelColumns = new Set(db.prepare("PRAGMA table_info(daily_wheel_spins)").all().map(row => row.name));
    for (const column of ["reward_status", "paddle_discount_id", "coupon_code", "coupon_attempt_started_at_ms"]) assert.equal(wheelColumns.has(column), true, "missing daily wheel column: " + column);
    const deviceColumns = new Set(db.prepare("PRAGMA table_info(devices)").all().map(row => row.name));
    const pairingColumns = new Set(db.prepare("PRAGMA table_info(pairing_challenges)").all().map(row => row.name));
    assert.equal(deviceColumns.has("credential_digest"), true);
    assert.equal(pairingColumns.has("device_credential_digest"), true);

    db.prepare("INSERT INTO accounts (id, created_at, updated_at) VALUES (?, ?, ?)").run("acct", "now", "now");
    for (const table of ["provider_oauth_states", "provider_connections", "integration_health", "chat_messages", "provider_events", "song_requests"]) {
      const schema = db.prepare("SELECT sql FROM sqlite_master WHERE type='table' AND name=?").get(table).sql;
      assert.doesNotMatch(schema, /kick/i, `Kick provider constraint remains in ${table}`);
    }
    db.prepare(
      "INSERT INTO song_requests (id, account_id, provider, requester_id, requester_name, raw_input, beatsaver_key, song_name, status, requested_at, updated_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
    ).run("downloaded-request", "acct", "twitch", "viewer-1", "Viewer", "!bsr abc123", "abc123", "Example Song", "downloaded", "now", "now");
    assert.equal(db.prepare("SELECT status FROM song_requests WHERE id = ?").get("downloaded-request").status, "downloaded");
    assert.throws(() => db.prepare("INSERT INTO provider_oauth_states (state_digest, account_id, provider, created_at, expires_at, consumed_at) VALUES (?, ?, ?, ?, ?, ?)")
      .run("state", "acct", "kick", "now", "later", null), /CHECK constraint failed/);
    assert.throws(() => db.prepare(
      "INSERT INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, ?, ?, ?, ?)",
    ).run("bad", "acct", "unknown", 0, "{}", "now"), /CHECK constraint failed/);
    assert.throws(() => db.prepare(
      "INSERT INTO chat_commands (id, account_id, command_key, module_key, action, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?, ?)",
    ).run("cmd", "acct", "hello", "chat", "reply", "now", "now"), /CHECK constraint failed/);
    db.prepare("INSERT INTO module_settings (id, account_id, module_key, enabled, settings_json, updated_at) VALUES (?, ?, ?, ?, ?, ?)")
      .run("ok", "acct", "chat", 1, "{}", "now");

    db.prepare("INSERT INTO release_updates (id, title, category, version, summary, changes_json, published_at) VALUES (?, ?, ?, ?, ?, ?, ?)")
      .run("release-1", "Release notes", "website", "0.1.0", "Update summary", JSON.stringify(["First change"]), "now");
    db.prepare("INSERT INTO release_update_reads (account_id, update_id, read_at) VALUES (?, ?, ?)")
      .run("acct", "release-1", "now");
    assert.equal(db.prepare("SELECT count(*) AS total FROM release_update_reads WHERE account_id = ?").get("acct").total, 1);
    assert.equal(db.prepare("SELECT tier, status FROM account_entitlements WHERE account_id = ?").get("acct").tier, "free");
    const passInsert = db.prepare(
      "INSERT INTO account_passes (id, account_id, pass_key, source, status, external_transaction_id, starts_at, expires_at, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)"
    );
    passInsert.run("pass-1", "acct", "tts_24h", "paddle", "active", "txn-1", "2026-11-30T00:00:00.000Z", "2026-12-01T00:00:00.000Z", "2026-11-30T00:00:00.000Z");
    assert.equal(db.prepare("SELECT pass_key FROM account_passes WHERE external_transaction_id = ?").get("txn-1").pass_key, "tts_24h");
    assert.throws(() => passInsert.run("pass-2", "acct", "tts_24h", "paddle", "active", "txn-1", "2026-11-30T00:00:00.000Z", "2026-12-01T00:00:00.000Z", "2026-11-30T00:00:00.000Z"), /UNIQUE constraint failed/);
    db.prepare("INSERT INTO paddle_webhook_events (event_id, event_type, occurred_at, processed_at) VALUES (?, ?, ?, ?)")
      .run("evt-1", "transaction.completed", "2026-11-30T00:00:00.000Z", "2026-11-30T00:00:01.000Z");
    assert.throws(() => db.prepare("INSERT INTO paddle_webhook_events (event_id, event_type, occurred_at, processed_at) VALUES (?, ?, ?, ?)")
      .run("evt-1", "transaction.completed", "2026-11-30T00:00:00.000Z", "2026-11-30T00:00:02.000Z"), /UNIQUE constraint failed/);
    db.prepare("INSERT INTO paddle_subscription_state (account_id, subscription_id, occurred_at, event_id) VALUES (?, ?, ?, ?)")
      .run("acct", "sub-1", "2026-11-30T00:00:00.000Z", "evt-sub-1");
    assert.throws(() => db.prepare(
      "INSERT INTO audio_assets (id, account_id, object_key, name, mime_type, bytes, duration_ms, sha256, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
    ).run("invalid-audio", "acct", "acct/invalid.wav", "Invalid", "audio/mpeg", 100, 1000, "hash", "now"), /CHECK constraint failed/);
    db.prepare("INSERT INTO audio_assets (id, account_id, object_key, name, mime_type, bytes, duration_ms, sha256, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)")
      .run("asset-1", "acct", "acct/asset-1.wav", "Alert", "audio/wav", 1024, 1000, "sha256", "now");
    assert.equal(db.prepare("SELECT asset_count, used_bytes FROM audio_storage_usage WHERE account_id = ?").get("acct").asset_count, 1);
    assert.equal(db.prepare("SELECT used_bytes FROM audio_storage_usage WHERE account_id = ?").get("acct").used_bytes, 1024);
    assert.equal(db.prepare("SELECT total_bytes FROM audio_global_storage_usage WHERE id = 1").get().total_bytes, 1024);
    assert.throws(() => db.prepare("UPDATE audio_global_storage_usage SET total_bytes = ? WHERE id = 1").run(9 * 1024 * 1024 * 1024), /CHECK constraint failed/);
    db.prepare("DELETE FROM audio_assets WHERE id = ? AND account_id = ?").run("asset-1", "acct");
    assert.equal(db.prepare("SELECT asset_count, used_bytes FROM audio_storage_usage WHERE account_id = ?").get("acct").asset_count, 0);
    assert.equal(db.prepare("SELECT total_bytes FROM audio_global_storage_usage WHERE id = 1").get().total_bytes, 0);
    const insertChat = db.prepare(
      "INSERT INTO chat_messages (id, account_id, provider, external_message_id, channel_id, channel_name, sender_id, sender_name, text, sent_at, received_at, badges_json) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
    );
    insertChat.run("m1", "acct", "twitch", "external-1", "channel-1", "Channel", "sender-1", "Viewer", "hello", "now", "now", "{}");
    assert.throws(() => insertChat.run("m2", "acct", "twitch", "external-1", "channel-1", "Channel", "sender-1", "Viewer", "duplicate", "now", "now", "{}"), /UNIQUE constraint failed/);
    assert.doesNotThrow(() => insertChat.run("m3", "acct", "youtube", "external-1", "channel-2", "Channel 2", "sender-2", "Viewer 2", "same ID, other provider", "now", "now", "{}"));

    db.prepare("INSERT INTO user (id, name, email, emailVerified, createdAt, updatedAt) VALUES (?, ?, ?, ?, ?, ?)")
      .run("u1", "Test User", "test@riftpulse.invalid", 0, Date.now(), Date.now());
    db.prepare("INSERT INTO session (id, expiresAt, token, createdAt, updatedAt, userId) VALUES (?, ?, ?, ?, ?, ?)")
      .run("s1", Date.now() + 60_000, "session-token-test", Date.now(), Date.now(), "u1");
    assert.equal(db.prepare("SELECT userId FROM session WHERE token = ?").get("session-token-test").userId, "u1");
    assert.equal(db.prepare("PRAGMA foreign_key_check").all().length, 0);
  } finally {
    db.close();
    rmSync(temp, { recursive: true, force: true });
  }
});


test("onboarding rollout opts in current sessions and existing inactive accounts stay completed", () => {
  const temp = mkdtempSync(join(tmpdir(), "riftpulse-onboarding-"));
  const db = new DatabaseSync(join(temp, "onboarding.sqlite"));
  try {
    db.exec("PRAGMA foreign_keys = ON");
    const onboardingIndex = migrationFiles.indexOf("0012_onboarding_preferences.sql");
    for (const name of migrationFiles.slice(0, onboardingIndex)) db.exec(readFileSync(join(root, "migrations", name), "utf8"));
    const now = Date.now();
    const insertUser = db.prepare("INSERT INTO user (id, name, email, emailVerified, createdAt, updatedAt) VALUES (?, ?, ?, 0, ?, ?)");
    insertUser.run("active-user", "Active", "active@riftpulse.invalid", now, now);
    insertUser.run("inactive-user", "Inactive", "inactive@riftpulse.invalid", now, now);
    db.prepare("INSERT INTO session (id, expiresAt, token, createdAt, updatedAt, userId) VALUES (?, ?, ?, ?, ?, ?)")
      .run("active-session", now + 60_000, "active-session-token", now, now, "active-user");
    const runMigration = name => db.exec(readFileSync(join(root, "migrations", name), "utf8"));
    runMigration("0012_onboarding_preferences.sql");
    runMigration("0012_onboarding_preferences.sql");
    runMigration("0013_song_request_runtime.sql");
    runMigration("0014_song_request_downloaded_status.sql");
    runMigration("0015_daily_wheel.sql");
    const active = JSON.parse(db.prepare("SELECT value_json FROM account_preferences WHERE account_id = ? AND preference_key = 'onboarding_v1'").get("active-user").value_json);
    const inactive = JSON.parse(db.prepare("SELECT value_json FROM account_preferences WHERE account_id = ? AND preference_key = 'onboarding_v1'").get("inactive-user").value_json);
    assert.equal(active.completed, false);
    assert.equal(active.source, "rollout_active_session");
    assert.equal(inactive.completed, true);
    assert.equal(inactive.source, "legacy_account");
  } finally {
    db.close();
    rmSync(temp, { recursive: true, force: true });
  }
});
test("daily wheel enforces a single spin until its server-stored cooldown expires", () => {
  const temp = mkdtempSync(join(tmpdir(), "riftpulse-wheel-"));
  const db = new DatabaseSync(join(temp, "wheel.sqlite"));
  try {
    db.exec("PRAGMA foreign_keys = ON");
    for (const sql of migrations) db.exec(sql);
    db.prepare("INSERT INTO accounts (id, created_at, updated_at) VALUES (?, ?, ?)").run("wheel-account", "now", "now");

    const saveSpin = db.prepare(
      "INSERT INTO daily_wheel_spins (account_id, segment_index, prize_key, prize_label, spun_at_ms, next_spin_at_ms) " +
      "VALUES (?, ?, 'none', 'No prize this time', ?, ?) " +
      "ON CONFLICT(account_id) DO UPDATE SET segment_index = excluded.segment_index, prize_key = excluded.prize_key, " +
      "prize_label = excluded.prize_label, spun_at_ms = excluded.spun_at_ms, next_spin_at_ms = excluded.next_spin_at_ms " +
      "WHERE daily_wheel_spins.next_spin_at_ms <= excluded.spun_at_ms " +
      "RETURNING segment_index, spun_at_ms, next_spin_at_ms"
    );

    const first = saveSpin.get("wheel-account", 3, 1_000, 1_000 + 86_400_000);
    assert.equal(first.segment_index, 3);
    assert.equal(first.next_spin_at_ms - first.spun_at_ms, 86_400_000);

    const blocked = saveSpin.get("wheel-account", 6, 2_000, 2_000 + 86_400_000);
    assert.equal(blocked, undefined, "a second spin cannot replace the current result before the cooldown");

    const next = saveSpin.get("wheel-account", 6, first.next_spin_at_ms, first.next_spin_at_ms + 86_400_000);
    assert.equal(next.segment_index, 6);
    assert.equal(next.spun_at_ms, first.next_spin_at_ms);

    assert.throws(() => saveSpin.get("wheel-account", 8, next.next_spin_at_ms, next.next_spin_at_ms + 86_400_000), /CHECK constraint failed/);
  } finally {
    db.close();
    rmSync(temp, { recursive: true, force: true });
  }
});

test("daily wheel reward migration converts legacy mystery results and constrains coupon state", () => {
  const temp = mkdtempSync(join(tmpdir(), "riftpulse-wheel-rewards-"));
  const db = new DatabaseSync(join(temp, "wheel-rewards.sqlite"));
  try {
    db.exec("PRAGMA foreign_keys = ON");
    for (const sql of migrations.slice(0, -1)) db.exec(sql);
    db.prepare("INSERT INTO accounts (id, created_at, updated_at) VALUES (?, ?, ?)").run("legacy-wheel-account", "now", "now");
    db.prepare("INSERT INTO daily_wheel_spins (account_id, segment_index, prize_key, prize_label, spun_at_ms, next_spin_at_ms) VALUES (?, ?, ?, ?, ?, ?)")
      .run("legacy-wheel-account", 4, "mystery_preview", "Mystery reward", 1_000, 86_401_000);
    db.exec(migrations.at(-1));
    const spin = db.prepare("SELECT prize_key, prize_label, reward_status, coupon_code, paddle_discount_id, coupon_attempt_started_at_ms FROM daily_wheel_spins WHERE account_id = ?")
      .get("legacy-wheel-account");
    assert.equal(spin.prize_key, "none");
    assert.equal(spin.prize_label, "No prize this time");
    assert.equal(spin.reward_status, "none");
    assert.equal(spin.coupon_code, null);
    assert.equal(spin.paddle_discount_id, null);
    assert.equal(spin.coupon_attempt_started_at_ms, null);
    assert.throws(() => db.prepare("UPDATE daily_wheel_spins SET reward_status = ? WHERE account_id = ?").run("delivered", "legacy-wheel-account"), /CHECK constraint failed/);
    assert.throws(() => db.prepare("UPDATE daily_wheel_spins SET coupon_code = ? WHERE account_id = ?").run("X".repeat(33), "legacy-wheel-account"), /CHECK constraint failed/);
  } finally {
    db.close();
    rmSync(temp, { recursive: true, force: true });
  }
});
