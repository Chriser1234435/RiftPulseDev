import type {D1Database} from './env.ts';
export async function previewAllowed(db:D1Database,id:string,verifyMember?:(discordId:string)=>Promise<boolean>){
 if(!verifyMember)return false;
 const row=await db.prepare("SELECT l.discord_id AS discordId FROM public_pulser_links l JOIN accounts a ON a.id=l.account_id WHERE l.account_id=? AND a.status='active' LIMIT 1").bind(id).first<{discordId:string}>();
 if(!row||!/^\d{17,20}$/.test(row.discordId))return false;
 try{return await verifyMember(row.discordId)}catch{return false}
}
export async function previewState(db:D1Database,id:string){
 const [r,live,health]=await Promise.all([
 db.prepare('SELECT COUNT(*) AS clears,COALESCE(MAX(difficulty=4),0) AS expertPlus,COALESCE(MAX(full_combo),0) AS fullCombo FROM v2_preview_results WHERE account_id=?').bind(id).first<{clears:number,expertPlus:number,fullCombo:number}>(),
 db.prepare('SELECT started_at FROM v2_preview_sessions WHERE account_id=?').bind(id).first<{started_at:string}>(),
 db.prepare("SELECT provider,viewer_count AS count,viewer_count_observed_at AS observed FROM integration_health WHERE account_id=? AND status='healthy'").bind(id).all<{provider:string,count:number|null,observed:string|null}>()
 ]);
 const events=live?await db.prepare("SELECT COALESCE(SUM(CASE WHEN kind='like' THEN COALESCE(quantity,1) ELSE 0 END),0) AS likes, SUM(CASE WHEN kind='gift' AND lower(currency) IN ('coin','coins','tiktok_coins') THEN amount END) AS coins FROM provider_events WHERE account_id=? AND provider='tiktok' AND received_at>=?").bind(id,live.started_at).first<{likes:number,coins:number|null}>():null;
 const viewers=(provider:string)=>{const row=health.results?.find(x=>x.provider===provider);return row?.observed&&Date.now()-Date.parse(row.observed)<120000?row.count:null};
 const clears=r?.clears||0,expertPlus=r?.expertPlus||0,fullCombo=r?.fullCombo||0;
 return {balance:(clears>=3?30:0)+(expertPlus?50:0)+(fullCombo?75:0),testOnly:true,clears,expertPlus,fullCombo,twitch:viewers('twitch'),tiktok:viewers('tiktok'),youtube:viewers('youtube'),likes:events?.likes??null,coins:events?.coins??null,liveStartedAt:live?.started_at??null};
}
export async function previewResult(db:D1Database,id:string,input:unknown){
 const r=input as {eventId?:string,difficulty?:number,fullCombo?:boolean}|null;
 if(!r||typeof r.eventId!=='string'||!/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(r.eventId)||!Number.isInteger(r.difficulty)||r.difficulty!<0||r.difficulty!>4||typeof r.fullCombo!=='boolean')return Response.json({error:'Invalid result'},{status:400});
 const result=await db.prepare('INSERT OR IGNORE INTO v2_preview_results(account_id,event_id,difficulty,full_combo) SELECT ?,?,?,? WHERE (SELECT count(*) FROM v2_preview_results WHERE account_id=? AND created_at>unixepoch()-60)<6 AND (SELECT count(*) FROM v2_preview_results WHERE account_id=?)<10000').bind(id,r.eventId,r.difficulty,r.fullCombo?1:0,id,id).run();
 if(!result.success)return Response.json({error:'Test storage unavailable'},{status:503});
 if(!result.meta?.changes && !await db.prepare("SELECT event_id FROM v2_preview_results WHERE account_id=? AND event_id=?").bind(id,r.eventId).first())return Response.json({error:"Retry later"},{status:429});
 return Response.json(await previewState(db,id),{headers:{'cache-control':'no-store'}});
}
