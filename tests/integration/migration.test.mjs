import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";

const root = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
const migrations = ["0001_initial.sql", "0002_auth.sql", "0003_chat_foundation.sql", "0004_provider_oauth_states.sql", "0005_kick_pkce.sql", "0006_provider_events.sql", "0007_youtube_live_chat_cursor.sql", "0008_provider_settings.sql", "0009_device_credentials.sql", "0010_release_updates.sql", "0011_remove_kick_provider.sql", "0012_onboarding_preferences.sql", "0013_song_request_runtime.sql", "0014_song_request_downloaded_status.sql", "0015_daily_wheel.sql"].map(name =>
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
    ];
    for (const table of expected) assert.equal(tables.has(table), true, `missing table: ${table}`);
    const healthColumns = new Set(db.prepare("PRAGMA table_info(integration_health)").all().map(row => row.name));
    assert.equal(healthColumns.has("viewer_count_observed_at"), true);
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
    for (const sql of migrations.slice(0, -4)) db.exec(sql);
    const now = Date.now();
    const insertUser = db.prepare("INSERT INTO user (id, name, email, emailVerified, createdAt, updatedAt) VALUES (?, ?, ?, 0, ?, ?)");
    insertUser.run("active-user", "Active", "active@riftpulse.invalid", now, now);
    insertUser.run("inactive-user", "Inactive", "inactive@riftpulse.invalid", now, now);
    db.prepare("INSERT INTO session (id, expiresAt, token, createdAt, updatedAt, userId) VALUES (?, ?, ?, ?, ?, ?)")
      .run("active-session", now + 60_000, "active-session-token", now, now, "active-user");
    db.exec(migrations.at(-4));
    db.exec(migrations.at(-3));
    db.exec(migrations.at(-2));
    db.exec(migrations.at(-1));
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
      "VALUES (?, ?, 'mystery_preview', 'Mystery reward', ?, ?) " +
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
