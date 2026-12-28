import { PROVIDERS, type ProviderKey } from "../../contracts/src/v1.ts";
import type { NormalizedChatMessage, NormalizedProviderEvent, ProviderEventKind, ProviderHealthSnapshot, ViewerAggregate } from "../../contracts/src/chat-v1.ts";

type Rec = Record<string, unknown>;
const rec = (v: unknown): Rec | null => typeof v === "object" && v !== null && !Array.isArray(v) ? v as Rec : null;
const child = (v: Rec | null, k: string): Rec | null => rec(v?.[k]);
const id = (v: unknown): string => typeof v === "string" ? v.trim().slice(0, 128) : typeof v === "number" && Number.isFinite(v) ? String(v) : "";
const text = (v: unknown, max: number): string => typeof v === "string" ? v.replace(/[\u0000-\u001f\u007f]/g, " ").replace(/\s+/g, " ").trim().slice(0, max) : "";
const date = (v: unknown, fallback: Date): string => {
  if (typeof v === "string" || typeof v === "number") {
    const numeric = typeof v === "string" && /^\d+(?:\.\d+)?$/.test(v) ? Number(v) : null;
    const value = numeric ?? v;
    const normalized = typeof value === "number" && Math.abs(value) < 1_000_000_000_000 ? value * 1000 : value;
    const parsed = new Date(normalized);
    if (Number.isFinite(parsed.getTime())) return parsed.toISOString();
  }
  return fallback.toISOString();
};
function normalize(input: {
  provider: ProviderKey; externalMessageId: unknown; channelId: unknown; channelName: unknown;
  senderId: unknown; senderName: unknown; body: unknown; sentAt: unknown; receivedAt: Date;
  moderator?: unknown; subscriber?: unknown; verified?: unknown; badges?: unknown;
}): NormalizedChatMessage | null {
  const externalMessageId = id(input.externalMessageId), channelId = id(input.channelId);
  const senderId = id(input.senderId), senderName = text(input.senderName, 80), body = text(input.body, 500);
  if (!externalMessageId || !channelId || !senderId || !senderName || !body) return null;
  const badgeList = Array.isArray(input.badges) ? input.badges.map(rec).filter(Boolean) as Rec[] : [];
  const badgeNames = badgeList.map(b => text(b.type ?? b.set_id ?? b.name, 40).toLowerCase());
  return {
    id: input.provider + ":" + externalMessageId, provider: input.provider, externalMessageId, channelId,
    channelName: text(input.channelName, 80) || channelId, senderId, senderName, text: body,
    sentAt: date(input.sentAt, input.receivedAt), receivedAt: input.receivedAt.toISOString(),
    badges: {
      moderator: input.moderator === true || badgeNames.some(b => b.includes("moderator") || b === "mod"),
      subscriber: input.subscriber === true || badgeNames.some(b => b.includes("subscriber") || b.includes("sub_gifter")),
      verified: input.verified === true || badgeNames.some(b => b.includes("verified")),
    },
  };
}

export function normalizeTwitchChatMessage(payload: unknown, receivedAt = new Date()): NormalizedChatMessage | null {
  const root = rec(payload), event = child(root, "event") ?? root, message = child(event, "message");
  if (!event || !message) return null;
  return normalize({
    provider: "twitch", externalMessageId: event.message_id, channelId: event.broadcaster_user_id,
    channelName: event.broadcaster_user_name, senderId: event.chatter_user_id, senderName: event.chatter_user_name,
    body: message.text, sentAt: event.sent_at, receivedAt, badges: event.badges,
  });
}

export function normalizeYouTubeChatMessage(payload: unknown, channelName = "", receivedAt = new Date()): NormalizedChatMessage | null {
  const root = rec(payload), snippet = child(root, "snippet"), author = child(root, "authorDetails");
  if (!root || !snippet || !author) return null;
  return normalize({
    provider: "youtube", externalMessageId: root.id, channelId: snippet.liveChatId,
    channelName: channelName || snippet.liveChatId, senderId: author.channelId, senderName: author.displayName,
    body: snippet.displayMessage ?? child(snippet, "textMessageDetails")?.messageText, sentAt: snippet.publishedAt,
    receivedAt, moderator: author.isChatModerator, subscriber: author.isChatSponsor, verified: author.isVerified,
  });
}

export function normalizeTikTokChatMessage(payload: unknown, channelId = "", channelName = "", receivedAt = new Date()): NormalizedChatMessage | null {
  const root = rec(payload), user = child(root, "user") ?? child(root, "userInfo");
  if (!root || !user) return null;
  const room = child(root, "room");
  return normalize({
    provider: "tiktok",
    externalMessageId: root.msgId ?? root.messageId ?? root.commentId ?? root.id ?? child(root, "common")?.msgId ?? child(root, "common")?.messageId,
    channelId: channelId || root.roomId || root.room_id || room?.id,
    channelName: channelName || text(root.roomName ?? room?.title, 80),
    senderId: user.userId ?? user.user_id ?? user.id,
    senderName: user.displayName ?? user.display_name ?? user.nickname ?? user.uniqueId ?? user.displayId ?? user.username,
    body: root.comment ?? root.text ?? root.content,
    sentAt: root.createTime ?? root.create_time ?? root.timestamp,
    receivedAt, moderator: root.isModerator ?? user.isModerator,
    subscriber: root.isSubscriber ?? user.isSubscriber, verified: user.isVerified,
  });
}

/** Normalize YouTube Live Chat event resources returned by liveChatMessages.list. */
export function normalizeYouTubeProviderEvent(payload: unknown, channelId: string, channelName = "", receivedAt = new Date()): NormalizedProviderEvent | null {
  const root = rec(payload), snippet = child(root, "snippet"), author = child(root, "authorDetails");
  if (!root || !snippet || !author || !id(channelId)) return null;
  const type = text(snippet.type, 80);
  const details = child(snippet, "superChatDetails") ?? child(snippet, "superStickerDetails")
    ?? child(snippet, "newSponsorDetails") ?? child(snippet, "memberMilestoneChatDetails")
    ?? child(snippet, "membershipGiftingDetails");
  const kind: ProviderEventKind | null = type === "superChatEvent" || type === "superStickerEvent" ? "super_chat"
    : type === "newSponsorEvent" || type === "memberMilestoneChatEvent" ? "subscription"
    : type === "membershipGiftingEvent" ? "gift" : null;
  if (!kind) return null;
  const rawMicros = details?.amountMicros;
  const micros = typeof rawMicros === "string" || typeof rawMicros === "number" ? Number(rawMicros) : NaN;
  const amount = Number.isFinite(micros) && micros >= 0 ? micros / 1_000_000 : null;
  const rawCount = details?.giftMembershipsCount ?? details?.memberMonth;
  const quantity = typeof rawCount === "number" && Number.isSafeInteger(rawCount) && rawCount >= 0 ? rawCount : null;
  const externalEventId = id(root.id);
  if (!externalEventId) return null;
  return {
    id: "youtube:" + externalEventId, provider: "youtube", externalEventId, kind, channelId: id(channelId),
    channelName: text(channelName, 80) || id(channelId), actorId: id(author.channelId) || null,
    actorName: text(author.displayName, 80) || null, message: text(details?.userComment ?? child(snippet, "textMessageDetails")?.messageText, 500) || null,
    itemName: kind === "gift" ? "membership gift" : kind === "subscription" ? text(details?.tier ?? details?.memberLevelName, 100) || "membership" : text(details?.tier, 100) || null,
    quantity, amount, currency: text(details?.currency, 8) || null,
    occurredAt: date(snippet.publishedAt, receivedAt), receivedAt: receivedAt.toISOString(),
  };
}
const TIKTOK_EVENT_KIND: Record<string, ProviderEventKind> = {
  follow: "follow", follow_event: "follow", subscribe: "subscription", subscription: "subscription",
  gift: "gift", gift_event: "gift", like: "like", like_event: "like", share: "share",
  share_event: "share", member: "member_join", member_join: "member_join",
  subnotify: "subscription", sub_notify: "subscription", roomuser: "viewer_count",
  room_user: "viewer_count", viewer_count: "viewer_count",
};

/** Normalize the unofficial TikTok LIVE connector's event callbacks without treating gifts as cash donations. */
export function normalizeTikTokProviderEvent(
  eventName: string, payload: unknown, channelId: string, channelName = "", receivedAt = new Date(),
): NormalizedProviderEvent | null {
  const root = rec(payload);
  const user = child(root, "user") ?? child(root, "gifter") ?? child(root, "userInfo");
  const kind = TIKTOK_EVENT_KIND[eventName.toLowerCase()];
  if (!root || !kind || !id(channelId)) return null;
  // The installed connector's protobuf payloads put event IDs/timestamps under
  // the nested event object; older adapter shapes may expose these under common.
  const eventMeta = child(root, "common") ?? child(root, "event");
  const eventTime = eventMeta?.createTime ?? root.createTime ?? root.create_time ?? root.timestamp;
  const eventId = id(eventMeta?.msgId ?? eventMeta?.messageId ?? eventMeta?.logId
    ?? root.eventId ?? root.event_id ?? root.msgId ?? root.messageId ?? root.logId ?? root.id
    ?? (eventTime !== undefined
      ? eventName + ":" + id(eventTime) + ":" + id(user?.userId ?? user?.user_id ?? user?.id)
      : kind === "viewer_count" ? eventName + ":" + id(root.totalUser ?? root.total ?? root.totalUserCount ?? root.viewerCount) + ":" + receivedAt.getTime()
      : kind === "gift" ? eventName + ":" + id(user?.userId ?? user?.user_id ?? user?.id) + ":" + id(root.giftId ?? child(root, "giftDetails")?.giftId) + ":" + receivedAt.getTime()
      : ""));
  if (!eventId) return null;
  const gift = child(root, "giftDetails") ?? child(root, "extendedGiftInfo") ?? child(root, "gift");
  const coinValue = gift?.diamondCount ?? gift?.diamond_count ?? root.diamondCount ?? root.diamond_count;
  const repeatValue = Number(root.repeatCount ?? root.repeat_count ?? 1);
  const coinTotal = kind==="gift" && typeof coinValue==="number" && Number.isSafeInteger(coinValue) && coinValue>=0 && Number.isSafeInteger(repeatValue) && repeatValue>0 && Number.isSafeInteger(coinValue*repeatValue) ? coinValue*repeatValue : null;
  const amountValue = coinTotal ?? root.amount ?? root.superChatAmount ?? root.bits;
  const amount = typeof amountValue === "number" && Number.isFinite(amountValue) && amountValue >= 0 ? amountValue : null;
  const quantityValue = kind === "viewer_count"
    ? root.viewerCount ?? root.totalUser ?? root.total ?? root.totalUserCount ?? root.memberCount
    : root.repeatCount ?? root.repeat_count ?? root.count ?? root.likeCount ?? root.subMonth ?? root.viewerCount ?? root.totalUserCount ?? root.memberCount;
  const parsedQuantity = typeof quantityValue === "number" ? quantityValue
    : typeof quantityValue === "string" && /^\d+$/.test(quantityValue) ? Number(quantityValue) : NaN;
  const quantity = Number.isSafeInteger(parsedQuantity) && parsedQuantity >= 0 ? parsedQuantity : null;
  return {
    id: "tiktok:" + eventId, provider: "tiktok", externalEventId: eventId, kind,
    channelId: id(channelId), channelName: text(channelName, 80) || id(channelId),
    actorId: id(user?.userId ?? user?.user_id ?? user?.id) || null,
    actorName: text(user?.displayName ?? user?.display_name ?? user?.nickname ?? user?.uniqueId ?? user?.displayId ?? user?.username, 80) || null,
    message: text(root.comment ?? root.message ?? root.text, 500) || null,
    itemName: text(gift?.giftName ?? gift?.name ?? root.giftName ?? root.gift_name ?? child(root, "trayInfo")?.name ?? (kind === "subscription" ? "TikTok LIVE subscription" : ""), 100) || null,
    quantity, amount, currency: coinTotal!==null?"coins":text(root.currency, 8) || null,
    occurredAt: date(eventTime, receivedAt),
    receivedAt: receivedAt.toISOString(),
  };
}

const PLATFORM_EVENT_KIND: Record<string, ProviderEventKind> = {
  "channel.follow": "follow", "channel.subscribe": "subscription", "channel.subscription.message": "subscription",
  "channel.subscription.gift": "gift", "channel.cheer": "bits", "channel.bits.use": "bits",
  "channel.raid": "raid", "channel.charity_campaign.donate": "donation",
  "channel.followed": "follow", "channel.subscription.new": "subscription",
  "channel.subscription.renewal": "subscription", "channel.subscription.gifts": "gift",
  "livestream.status.updated": "other", "livestream.metadata.updated": "other",
};

/** Normalize documented Twitch EventSub payloads into the shared event contract. */
export function normalizePlatformProviderEvent(
  provider: "twitch" | "youtube", eventName: string, payload: unknown,
  externalEventId = "", receivedAt = new Date(),
): NormalizedProviderEvent | null {
  const root = rec(payload);
  const event = child(root, "event") ?? root;
  const broadcaster = child(event, "broadcaster") ?? child(root, "broadcaster");
  const kind = PLATFORM_EVENT_KIND[eventName];
  if (!root || !event || !kind) return null;
  const channelId = id(event.broadcaster_user_id ?? event.to_broadcaster_user_id ?? broadcaster?.user_id);
  const channelName = text(event.broadcaster_user_name ?? event.to_broadcaster_user_name ?? broadcaster?.username, 80);
  if (!channelId) return null;
  const user = child(event, "user") ?? child(event, "gifter") ?? child(event, "follower") ?? child(event, "subscriber") ?? child(event, "sender");
  const donation = child(event, "charity_donation") ?? child(event, "donation");
  const gift = child(event, "gift");
  const rawAmount = event.bits ?? event.amount ?? donation?.value ?? donation?.amount;
  const amount = typeof rawAmount === "number" && Number.isFinite(rawAmount) && rawAmount >= 0 ? rawAmount : null;
  const rawQuantity = event.total ?? event.giftees_count ?? event.viewers ?? event.viewer_count ?? event.count ?? gift?.amount;
  const quantity = typeof rawQuantity === "number" && Number.isSafeInteger(rawQuantity) && rawQuantity >= 0 ? rawQuantity : null;
  const occurredAt = event.followed_at ?? event.subscribed_at ?? event.created_at ?? event.started_at ?? event.ended_at ?? event.timestamp;
  const name = text(event.user_name ?? event.user_login ?? event.follower_user_name ?? event.username
    ?? user?.user_name ?? user?.username ?? event.gifter_user_name ?? event.from_broadcaster_user_name, 80);
  const itemName = text(gift?.name ?? event.tier ?? event.gift_name ?? event.reward_name ?? (kind === "gift" ? "subscription gift" : ""), 100) || null;
  const eventId = id(externalEventId || event.id || event.message_id || event.event_id
    || (occurredAt ? eventName + ":" + id(occurredAt) + ":" + id(event.user_id ?? user?.user_id) : ""));
  if (!eventId) return null;
  const donationCurrency = child(event, "amount")?.currency ?? donation?.currency ?? event.currency;
  return {
    id: provider + ":" + eventId, provider, externalEventId: eventId, kind, channelId,
    channelName: channelName || channelId, actorId: id(event.user_id ?? event.userId ?? user?.user_id) || null,
    actorName: name || null, message: text(event.message ?? event.system_message ?? event.description, 500) || null,
    itemName, quantity, amount, currency: text(donationCurrency, 8) || null,
    occurredAt: date(occurredAt, receivedAt), receivedAt: receivedAt.toISOString(),
  };
}
export class ChatMessageDeduplicator {
  private readonly seen = new Map<string, number>();
  constructor(privateTtlMs = 600_000, privateMaxEntries = 5000) {
    if (!Number.isFinite(privateTtlMs) || privateTtlMs < 1 || !Number.isInteger(privateMaxEntries) || privateMaxEntries < 1) throw new Error("Invalid dedupe bounds");
    this.ttlMs = privateTtlMs; this.maxEntries = privateMaxEntries;
  }
  private readonly ttlMs: number;
  private readonly maxEntries: number;
  accept(message: Pick<NormalizedChatMessage, "provider" | "externalMessageId">, nowMs = Date.now()): boolean {
    for (const [key, seenAt] of this.seen) if (nowMs - seenAt >= this.ttlMs) this.seen.delete(key);
    const key = message.provider + ":" + message.externalMessageId;
    if (this.seen.has(key)) return false;
    this.seen.set(key, nowMs);
    while (this.seen.size > this.maxEntries) this.seen.delete(this.seen.keys().next().value!);
    return true;
  }
  get size(): number { return this.seen.size; }
}

export function reconnectDelayMs(attempt: number, random = Math.random, baseMs = 1000, capMs = 60_000): number {
  const n = Math.max(0, Math.min(30, Math.floor(Number.isFinite(attempt) ? attempt : 0)));
  return Math.floor(Math.max(0, Math.min(1, random())) * Math.min(capMs, baseMs * (2 ** n)));
}

export function emptyProviderHealth(provider: ProviderKey, observedAt = new Date()): ProviderHealthSnapshot {
  return { provider, state: "disconnected", observedAt: observedAt.toISOString(),
    lastMessageAt: null, viewerCount: null, viewerCountObservedAt: null,
    detailCode: provider === "tiktok" ? "unofficial_connector_not_configured" : "not_connected", unofficial: provider === "tiktok" };
}

export function aggregateViewerCounts(snapshots: readonly ProviderHealthSnapshot[], now = new Date(), maxAgeMs = 90_000): ViewerAggregate {
  const map = new Map(snapshots.map(s => [s.provider, s]));
  const includedProviders: ProviderKey[] = [], missingProviders: ProviderKey[] = [];
  let total = 0;
  for (const provider of PROVIDERS) {
    const s = map.get(provider), at = s?.viewerCountObservedAt ? Date.parse(s.viewerCountObservedAt) : NaN;
    const fresh = Number.isFinite(at) && now.getTime() >= at && now.getTime() - at <= maxAgeMs;
    if (s && (s.state === "connected" || s.state === "degraded") && fresh && Number.isSafeInteger(s.viewerCount) && (s.viewerCount ?? -1) >= 0) {
      includedProviders.push(provider); total += s.viewerCount!;
    } else missingProviders.push(provider);
  }
  return { total: includedProviders.length ? total : null, includedProviders, missingProviders, partial: includedProviders.length > 0 && missingProviders.length > 0 };
}
