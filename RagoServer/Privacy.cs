using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace RagoServer
{
    /// <summary>
    /// The public privacy policy, served by the game server at /privacy (no login) - the address on the Meta store listing
    /// and the Data Use Checkup. (3.82) Rewritten to cover what Meta's Developer Data Use Policy asks a privacy policy to
    /// say: who runs the app and how to reach them, what is collected and why, Meta platform data, how long things are
    /// kept, who it's shared with, and exactly how to get your data deleted.
    ///
    /// Who runs the game and how to reach them come from the server's environment, so nothing personal is in the code:
    ///   RAGO_OWNER   - the person or company responsible (the "data controller"), e.g. their full legal name
    ///   RAGO_CONTACT - an email address for privacy questions and deletion requests
    /// Whether or not those are set, the page has its own CONTACT FORM (questions, "send me my data", "delete my data"):
    /// requests are kept in privacy_requests.tsv and listed on the owner panel, so there is always a working way to reach
    /// the developer straight from the policy.
    /// </summary>
    static partial class Program
    {
        const string PrivacyUpdated = "December 4, 2026";

        // ------------------------------------------------------------------------------------------- contact requests
        sealed class PrivacyRequest { public int Id; public string At = "", Kind = "", Callsign = "", Email = "", Message = "", Status = "new"; }
        static readonly List<PrivacyRequest> PrivacyRequests = new List<PrivacyRequest>();
        static bool _privLoaded;
        static readonly Dictionary<string, List<long>> PrivacyRate = new Dictionary<string, List<long>>();
        static readonly string[] PrivacyKinds = { "question", "access", "delete", "other" };

        static void LoadPrivacyRequests()
        {
            if (_privLoaded) return; _privLoaded = true;
            foreach (var f in Lines("privacy_requests.tsv"))
                if (f.Length >= 7 && int.TryParse(f[0], out int id))
                    PrivacyRequests.Add(new PrivacyRequest { Id = id, At = f[1], Kind = f[2], Callsign = Unb64(f[3]), Email = Unb64(f[4]), Message = Unb64(f[5]), Status = f[6] });
        }
        static void SavePrivacyRequests() =>
            Save("privacy_requests.tsv", PrivacyRequests.Select(r => string.Join("\t", r.Id, r.At, r.Kind, Convert.ToBase64String(Encoding.UTF8.GetBytes(r.Callsign)),
                Convert.ToBase64String(Encoding.UTF8.GetBytes(r.Email)), Convert.ToBase64String(Encoding.UTF8.GetBytes(r.Message)), r.Status)));
        static string Unb64(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s ?? "")); } catch { return ""; } }

        /// <summary>A form sent from the privacy page (under the lock). Returns the message shown back on the page.</summary>
        static (bool ok, string msg) OnPrivacyForm(Dictionary<string, string> f, string ip)
        {
            string G(string k) => f.TryGetValue(k, out var v) ? (v ?? "").Trim() : "";
            if (G("website").Length > 0) return (true, "Thanks - your message was sent.");   // a bot filled the hidden field: pretend it worked
            string kind = PrivacyKinds.Contains(G("kind")) ? G("kind") : "question";
            string callsign = Cut(G("callsign"), 40), email = Cut(G("email"), 120), message = Cut(G("message"), 2000);
            if (message.Length == 0 && kind != "delete" && kind != "access") return (false, "Please write a message.");
            if ((kind == "delete" || kind == "access") && callsign.Length == 0) return (false, "Please give your callsign (like GHOST#0193) so we know which account it is.");
            if (email.Length > 0 && (!email.Contains('@') || email.Contains(' '))) return (false, "That email address doesn't look right - leave it empty if you don't want a reply by email.");
            // at most 5 a day from one internet address, and 100 a day in all (a flood can't fill the disk). The address only
            // counts when the web proxy passes it on (X-Real-IP / X-Forwarded-For) - without it everyone would look the same
            long now = Now;
            List<long> times = null;
            if (!string.IsNullOrEmpty(ip))
            {
                if (!PrivacyRate.TryGetValue(ip, out times)) PrivacyRate[ip] = times = new List<long>();
                times.RemoveAll(t => now - t > 86400);
            }
            LoadPrivacyRequests();
            int today = PrivacyRequests.Count(r => DateTime.TryParse(r.At, out var at) && DateTime.UtcNow - at < TimeSpan.FromDays(1));
            if ((times != null && times.Count >= 5) || today >= 100) return (false, "Too many messages - please try again tomorrow.");
            times?.Add(now);
            var req = new PrivacyRequest { Id = (PrivacyRequests.Count == 0 ? 1 : PrivacyRequests.Max(r => r.Id) + 1), At = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm"), Kind = kind, Callsign = callsign, Email = email, Message = message };
            PrivacyRequests.Add(req);
            while (PrivacyRequests.Count > 1000) PrivacyRequests.RemoveAt(0);
            SavePrivacyRequests();
            Note("PRIVACY REQUEST #" + req.Id + " (" + KindName(kind) + ")" + (callsign.Length > 0 ? " from " + callsign : ""));
            string what = kind == "delete" ? "Your deletion request (#" + req.Id + ") was received. We'll delete the data for " + callsign + " within 30 days."
                        : kind == "access" ? "Your request (#" + req.Id + ") was received. We'll get back to you within 30 days."
                        : "Thanks - your message (#" + req.Id + ") was sent.";
            return (true, what + (email.Length > 0 ? " We'll reply to " + email + "." : kind == "delete" ? " You didn't leave an email address, so we can't confirm by email, but it will still be done." : " You didn't leave an email address, so we can't reply to you directly."));
        }

        static string KindName(string k) => k == "access" ? "send me my data" : k == "delete" ? "delete my data" : k == "other" ? "other" : "question";

        static string PrivacyDone(string id)
        {
            LoadPrivacyRequests();
            var r = int.TryParse(id, out int n) ? PrivacyRequests.FirstOrDefault(x => x.Id == n) : null;
            if (r == null) return "No such request";
            r.Status = r.Status == "done" ? "new" : "done";
            SavePrivacyRequests();
            return "Privacy request #" + r.Id + (r.Status == "done" ? " marked done" : " opened again");
        }

        /// <summary>The owner panel's list of messages from the privacy page, open ones first.</summary>
        static void PrivacyPanel(StringBuilder sb, string sess)
        {
            LoadPrivacyRequests();
            int open = PrivacyRequests.Count(r => r.Status != "done");
            sb.Append("<h2>Privacy requests (").Append(open).Append(" open)</h2><p class=dim>Sent from the contact form on <a href='privacy'>/privacy</a>. ")
              .Append("The policy promises an answer within 30 days. For <b>delete my data</b>: wipe the player (Wipe button) and delete their cloud save, then press Done.</p>");
            if (PrivacyRequests.Count == 0) { sb.Append("<p class=dim>None yet.</p>"); return; }
            sb.Append("<table><tr><th>#</th><th>When (UTC)</th><th>What</th><th>Callsign</th><th>Reply to</th><th>Message</th><th></th></tr>");
            foreach (var r in PrivacyRequests.OrderBy(r => r.Status == "done").ThenByDescending(r => r.Id).Take(80))
            {
                bool done = r.Status == "done";
                sb.Append("<tr").Append(done ? " class=dim" : "").Append("><td>").Append(r.Id).Append("</td><td>").Append(H(r.At)).Append("</td><td>")
                  .Append(r.Kind == "delete" && !done ? "<b style='color:#f55'>DELETE MY DATA</b>" : H(KindName(r.Kind))).Append("</td><td>").Append(H(r.Callsign))
                  .Append("</td><td>").Append(H(r.Email)).Append("</td><td>").Append(H(r.Message).Replace("\n", "<br>")).Append("</td><td>")
                  .Append(Btn(sess, "privdone", r.Id.ToString(), done ? "Re-open" : "Done", "<input type=hidden name=id value='" + r.Id + "'>", done ? "" : "green")).Append("</td></tr>");
            }
            sb.Append("</table>");
        }

        // ------------------------------------------------------------------------------------------- the page
        static string PrivacyPage(string notice = null, bool ok = true)
        {
            string owner = Environment.GetEnvironmentVariable("RAGO_OWNER");
            string contact = Environment.GetEnvironmentVariable("RAGO_CONTACT");
            bool hasOwner = !string.IsNullOrWhiteSpace(owner), hasMail = !string.IsNullOrWhiteSpace(contact);
            string who = hasOwner ? H(owner.Trim()) : "the independent developer of Rago Extract";
            string mail = hasMail ? "<a href='mailto:" + H(contact.Trim()) + "'>" + H(contact.Trim()) + "</a>" : "";
            string reach = hasMail ? "by email at " + mail + " or with the <a href='#contact'>contact form</a> on this page"
                                   : "with the <a href='#contact'>contact form</a> at the bottom of this page";

            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=en><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>")
              .Append("<title>Privacy Policy - Rago Extract</title><meta name=description content='How the VR game Rago Extract collects, uses and protects your information.'>")
              .Append("<style>").Append(PrivacyCss).Append("</style></head><body><main>");
            if (notice != null) sb.Append("<p class='note ").Append(ok ? "good" : "bad").Append("' role=status>").Append(H(notice)).Append("</p>");

            sb.Append(@"
<header>
<p class=kicker>Rago Extract</p>
<h1>Privacy Policy</h1>
<p class=meta>Effective date: " + PrivacyUpdated + @" &middot; Applies to the Rago Extract app for Meta Quest (and PC) and its game server at game.idrk.dev</p>
</header>

<nav aria-label='On this page'><ol>
<li><a href='#who'>Who we are</a></li><li><a href='#summary'>Summary</a></li><li><a href='#collect'>Information we collect</a></li>
<li><a href='#meta'>Meta platform data</a></li><li><a href='#use'>How we use it</a></li><li><a href='#share'>Who we share it with</a></li>
<li><a href='#keep'>How long we keep it</a></li><li><a href='#rights'>Your rights and deleting your data</a></li><li><a href='#children'>Children</a></li>
<li><a href='#security'>Security</a></li><li><a href='#where'>Where your data is stored</a></li><li><a href='#changes'>Changes</a></li><li><a href='#contact'>Contact us</a></li>
</ol></nav>

<section id=who><h2>1. Who we are</h2>
<p>Rago Extract is a multiplayer VR extraction shooter. It is developed and run by " + who + @" (""we"", ""us""), who is responsible for the information described here. You can reach us " + reach + @". We answer every privacy request within 30 days.</p>
</section>

<section id=summary><h2>2. Summary</h2><ul>
<li>We only use what the game needs to work: your in-game callsign, a random player ID, a device ID, your game progress, and what you do in multiplayer.</li>
<li>Voice chat and your movements are passed live to other players in your game. <b>We never record or store voice chat.</b></li>
<li>We don't show ads, don't sell or rent your data, and don't use analytics, advertising or tracking tools.</li>
<li>Purchases are handled by Meta (or Steam on PC). <b>We never see your payment details.</b></li>
<li>You can ask us for a copy of your data, or to delete it, at any time with the <a href='#contact'>form below</a>.</li>
</ul></section>

<section id=collect><h2>3. Information we collect</h2>
<div class=scroll><table>
<thead><tr><th scope=col>Information</th><th scope=col>Why we need it</th><th scope=col>How long we keep it</th></tr></thead><tbody>
<tr><td><b>Callsign</b> (the name you choose in the game)</td><td>So other players can see, find and invite you, and for the player market.</td><td>Until you ask us to delete it.</td></tr>
<tr><td><b>Player ID</b> (a random code the game creates on your headset) and a <b>device ID</b> (a one-way scrambled code from your device)</td><td>To recognise your account between sessions, keep your progress and black-market shop, and enforce bans on cheaters.</td><td>Until you ask us to delete it. Ban records are kept while the ban lasts.</td></tr>
<tr><td><b>IP address</b> and game version</td><td>To connect you to the game server and other players, protect the server from abuse, and let a ban cover a cheater's connection.</td><td>Server logs: no more than 30 days. Your most recent IP address is kept with your player record until you ask us to delete it.</td></tr>
<tr><td><b>Your game save</b> (stash, money, level, gear, bunker, raid stats)</td><td>So your progress can be restored if your device is reset, and checked for cheating. Moderators can see your level and money to keep the game fair.</td><td>Until you ask us to delete it, or until your progress is reset (for example a new season).</td></tr>
<tr><td><b>Voice chat</b> (microphone, only when voice chat is on)</td><td>Your voice is sent live to nearby players in the same game.</td><td><b>Never stored.</b> It is passed on and gone.</td></tr>
<tr><td><b>Head and hand positions</b></td><td>Sent live to other players in your game so they can see your body and what you're doing.</td><td>Never stored.</td></tr>
<tr><td><b>Black-market listings, trades and sales</b></td><td>To keep your shop open while you're offline and pay you for sales.</td><td>Until the listing is sold or removed. A record of sold items is kept so nothing can be bought twice.</td></tr>
<tr><td><b>Moderation records</b> (bans, wipes and kicks, with the reason)</td><td>To keep the game fair and safe.</td><td>While they are relevant (a ban: while it lasts).</td></tr>
<tr><td><b>Messages you send us</b> (with the form on this page: your callsign, message, and an email address if you choose to give one)</td><td>To answer you and carry out your request.</td><td>Up to 12 months after your request is closed.</td></tr>
</tbody></table></div>
<p>Settings, and any videos you record with the in-game camera, are saved <b>only on your own device</b> and are never uploaded by us.</p>
</section>

<section id=meta><h2>4. Meta platform data</h2>
<p>On Meta Quest the game uses these features of the Meta Horizon platform:</p>
<div class=scroll><table>
<thead><tr><th scope=col>Meta data</th><th scope=col>What we use it for</th><th scope=col>Stored by us?</th></tr></thead><tbody>
<tr><td><b>User ID</b></td><td>To check which add-ons (DLC) you own, so we can unlock them, including after a reinstall. A one-way scrambled code made from it is sent to our server so a ban for cheating stays on your account if the game is reinstalled.</td><td>The ID itself never leaves your headset. Only the scrambled code is kept, with your player record, until you ask us to delete it (or while a ban on it lasts).</td></tr>
<tr><td><b>In-app purchases and downloadable content</b></td><td>To let you buy DLC packs through Meta's checkout and to unlock the packs you own. Meta handles the payment.</td><td>No payment details ever reach us. Which packs you own is saved in your game save so they stay unlocked.</td></tr>
<tr><td><b>User age group</b></td><td>To give younger players a restricted experience (for example, no voice chat with strangers).</td><td>No. It is checked on your headset when needed.</td></tr>
<tr><td><b>Entitlement and app integrity check</b></td><td>To confirm the game is a genuine copy from the Meta Horizon Store, to stop cheating with modified copies.</td><td>A short record that the check passed (your player ID, the time and a device code), kept for 12 hours, and a one-way scrambled code of the headset ID Meta includes in the check, kept with your player record so a ban stays on the headset after a reinstall.</td></tr>
</tbody></table></div>
<p>We use Meta platform data <b>only</b> to provide these features of the game. We do not sell it, use it for advertising or to build profiles, share it with data brokers, or use it for anything other than what is described here.</p>
</section>

<section id=use><h2>5. How we use your information</h2><ul>
<li>To run the game: connect you to the server, let you play with other people, and save your progress.</li>
<li>To run the player market, parties and friends lists.</li>
<li>To keep the game fair and safe: detect cheating, and let moderators act on reports.</li>
<li>To answer your messages and requests.</li>
</ul>
<p>Where the law asks for a reason (a ""legal basis""), we rely on what is necessary to provide the game you asked for, our legitimate interest in keeping it fair and secure, and your consent for voice chat (which you can turn off at any time).</p>
</section>

<section id=share><h2>6. Who we share it with</h2><ul>
<li><b>Other players</b> see your callsign, your voice (when you use voice chat), your movements and your shop listings while you play or trade with them.</li>
<li><b>Hetzner Online GmbH</b> hosts our game server in the European Union. It runs the server for us and does not use your data for anything else.</li>
<li><b>Meta</b> (and <b>Valve / Steam</b> on PC) handle your platform account and purchases under their own privacy policies.</li>
<li><b>Authorities</b>, only if the law requires it, and only the minimum needed.</li>
</ul>
<p>We do not sell, rent or trade your information, and we don't share it with advertisers or data brokers.</p>
</section>

<section id=keep><h2>7. How long we keep it</h2>
<p>We keep information only as long as described in the tables above. When you ask us to delete your data, we delete it within 30 days. Anything on your own device stays there until you uninstall the game or delete it.</p>
</section>

<section id=rights><h2>8. Your rights and how to delete your data</h2>
<p>You can ask us at any time to:</p>
<ul><li><b>Get a copy</b> of the information we hold about you.</li><li><b>Delete</b> your information.</li><li><b>Correct</b> it, or object to how we use it.</li></ul>
<p><b>To delete your data:</b></p>
<ol class=steps>
<li>Fill in the <a href='#contact'>contact form</a> below and choose <b>Delete my data</b>.</li>
<li>Enter your callsign exactly as it shows in the game (for example GHOST#0193), so we know which account is yours.</li>
<li>We delete your player record, game save, black-market shop and messages within 30 days. If you left an email address, we confirm when it's done.</li>
</ol>
<p>Records of bans for cheating may be kept for as long as the ban lasts, so the same person can't simply start again. Voice chat and movements are never stored, so there is nothing to delete. To remove what is saved on your headset, uninstall the game.</p>
<p>Depending on where you live (for example the EU, the UK or California) you may have further rights, and you can complain to your local data protection authority. We'd appreciate the chance to help first.</p>
</section>

<section id=children><h2>9. Children</h2>
<p>Rago Extract is a shooter with realistic weapons, meant for teens and adults. It is not directed at children under 13, and we don't knowingly collect personal information from children under 13. Meta tells the game a player's age group, and younger players get a restricted experience. If you believe a child under 13 has used the game, contact us and we will delete their information.</p>
</section>

<section id=security><h2>10. Security</h2>
<p>We keep as little information as we can. Connections to the game server's web pages are encrypted (HTTPS), game saves are sealed so they can't be edited, and only the owner and approved moderators can act on accounts, through a password-protected panel. No system is perfectly secure, but we work to protect your information.</p>
</section>

<section id=where><h2>11. Where your data is stored</h2>
<p>Our game server is in the European Union. If you play from somewhere else, your information is sent there to run the game, and is protected as described in this policy.</p>
</section>

<section id=changes><h2>12. Changes to this policy</h2>
<p>If we change this policy we will update this page and the effective date at the top. Important changes will also be mentioned in the game's patch notes.</p>
</section>

<section id=contact><h2>13. Contact us</h2>
<p>Questions, requests for your data, or deleting your data: " + (hasMail ? "email " + mail + ", or use this form." : "use this form.") + @" We answer within 30 days.</p>
" + (notice != null ? "<p class='note " + (ok ? "good" : "bad") + "' role=status>" + H(notice) + "</p>" : "") + @"
<form method=post action='privacy#contact' class=card>
<label>What is it about?<select name=kind>
<option value=question>A question about privacy</option><option value=access>Send me a copy of my data</option><option value=delete>Delete my data</option><option value=other>Something else</option>
</select></label>
<label>Your callsign <span class=opt>(needed to find your account, e.g. GHOST#0193)</span><input name=callsign maxlength=40 autocomplete=off></label>
<label>Your email address <span class=opt>(optional - only if you want a reply by email)</span><input name=email type=email maxlength=120 autocomplete=email></label>
<label>Message<textarea name=message rows=5 maxlength=2000></textarea></label>
<div class=hp aria-hidden=true><label>Leave this empty<input name=website tabindex=-1 autocomplete=off></label></div>
<button type=submit>Send</button>
<p class=small>What you send here is used only to answer you, and is kept as described in section 3.</p>
</form>
</section>
</main></body></html>");
            return sb.ToString();
        }

        const string PrivacyCss =
            ":root{color-scheme:light;--ink:#1d2125;--dim:#5b636b;--line:#dfe3e7;--bg:#f6f7f8;--card:#fff;--accent:#1f5fae}" +
            "*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:16px/1.6 system-ui,-apple-system,'Segoe UI',Roboto,sans-serif}" +
            "main{max-width:820px;margin:0 auto;padding:28px 20px 60px}header{margin-bottom:18px}.kicker{margin:0;color:var(--accent);font-weight:600;letter-spacing:.04em;text-transform:uppercase;font-size:13px}" +
            "h1{font-size:32px;line-height:1.2;margin:4px 0 6px}.meta{color:var(--dim);font-size:14px;margin:0}h2{font-size:21px;margin:34px 0 10px;padding-top:6px;border-top:1px solid var(--line)}" +
            "nav{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:10px 18px}nav ol{margin:0;padding-left:20px;columns:2;column-gap:28px}nav li{font-size:15px;break-inside:avoid}" +
            "a{color:var(--accent)}.scroll{overflow-x:auto}table{border-collapse:collapse;width:100%;background:var(--card);border:1px solid var(--line);border-radius:10px;font-size:15px}" +
            "th,td{text-align:left;vertical-align:top;padding:9px 11px;border-bottom:1px solid var(--line)}th{background:#eef1f4;font-weight:600}tr:last-child td{border-bottom:0}" +
            ".steps li{margin:4px 0}.card{background:var(--card);border:1px solid var(--line);border-radius:10px;padding:16px;display:grid;gap:12px;max-width:560px}" +
            "label{display:grid;gap:4px;font-weight:600;font-size:15px}.opt{font-weight:400;color:var(--dim);font-size:13px}" +
            "input,select,textarea{font:inherit;font-weight:400;padding:8px 10px;border:1px solid #c4cad0;border-radius:8px;background:#fff;color:var(--ink);width:100%}" +
            "button{font:inherit;font-weight:600;padding:9px 18px;border:0;border-radius:8px;background:var(--accent);color:#fff;cursor:pointer;justify-self:start}button:hover{background:#174a88}" +
            ".small{font-size:13px;color:var(--dim);margin:0}.hp{position:absolute;left:-9999px;width:1px;height:1px;overflow:hidden}" +
            ".note{padding:12px 14px;border-radius:10px;font-weight:600}.note.good{background:#e4f4e8;color:#14532d}.note.bad{background:#fde8e6;color:#7f1d1d}" +
            "@media(max-width:600px){h1{font-size:26px}nav ol{columns:1}th,td{padding:7px 8px;font-size:14px}}" +
            "@media print{nav,form{display:none}body{background:#fff}}";
    }
}
