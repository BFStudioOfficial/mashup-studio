using System.Collections.Generic;
using System.Windows;

namespace NovaAFK
{
    /// <summary>
    /// Alle tekster i appen på dansk og engelsk.
    /// XAML bruger {DynamicResource s.nøgle}, koden bruger Loc.T("nøgle").
    /// </summary>
    internal static class Loc
    {
        public static string Lang { get; private set; } = "en";

        // nøgle -> { dansk, engelsk }
        private static readonly Dictionary<string, string[]> Strings = new Dictionary<string, string[]>
        {
            ["tagline"] = new[] { "Anti-AFK til Roblox", "Anti-AFK for Roblox" },
            ["tip.tray"] = new[] { "Skjul i systembakken", "Hide to tray" },
            ["tip.close"] = new[] { "Luk", "Close" },

            ["status"] = new[] { "Status", "Status" },
            ["state.running"] = new[] { "Kører", "Running" },
            ["state.stopped"] = new[] { "Stoppet", "Stopped" },
            ["center.running"] = new[] { "har kørt i", "running for" },
            ["center.stopped"] = new[] { "tryk start", "press start" },
            ["stat.last"] = new[] { "Sidst", "Last" },
            ["stat.actions"] = new[] { "Handlinger", "Actions" },
            ["stat.roblox"] = new[] { "Roblox", "Roblox" },
            ["roblox.found"] = new[] { "Fundet", "Found" },
            ["roblox.missing"] = new[] { "Ikke åben", "Not open" },
            ["roblox.searching"] = new[] { "Søger…", "Looking…" },
            ["btn.start"] = new[] { "Start", "Start" },
            ["btn.stop"] = new[] { "Stop", "Stop" },
            ["log.title"] = new[] { "Aktivitet", "Activity" },

            ["settings"] = new[] { "Indstillinger", "Settings" },
            ["info.title"] = new[] { "Kører til du stopper den", "Runs until you stop it" },
            ["info.body"] = new[] { "Tryk Start og gå fra computeren. Den bliver ved, indtil du trykker Stop eller din genvejstast.",
                                    "Hit Start and walk away. It keeps going until you press Stop or your hotkey." },
            ["sec.actions"] = new[] { "Hvad den gør", "What it does" },
            ["walk"] = new[] { "Gå lidt rundt", "Walk around" },
            ["walk.hint"] = new[] { "Et par skridt frem og tilbage", "A few steps back and forth" },
            ["jump"] = new[] { "Hop", "Jump" },
            ["jump.hint"] = new[] { "Mellemrum", "Spacebar" },
            ["camera"] = new[] { "Drej kameraet", "Turn the camera" },
            ["camera.hint"] = new[] { "Piletasterne venstre og højre", "Left and right arrow keys" },
            ["click"] = new[] { "Klik", "Click" },
            ["click.hint"] = new[] { "Kun når musen er over Roblox", "Only when your mouse is over Roblox" },
            ["sec.other"] = new[] { "Andet", "Other" },
            ["focus"] = new[] { "Hent Roblox frem", "Bring Roblox to the front" },
            ["focus.hint"] = new[] { "Skifter selv til Roblox-vinduet", "Switches to the Roblox window for you" },
            ["random"] = new[] { "Tilfældige pauser", "Random pauses" },
            ["random.hint"] = new[] { "Ikke præcis samme rytme hver gang", "Not the exact same rhythm every time" },
            ["tray"] = new[] { "Luk til systembakken", "Close to tray" },
            ["tray.hint"] = new[] { "X skjuler appen i stedet for at lukke den", "X hides the app instead of quitting" },

            ["footer"] = new[] { "starter og stopper, også inde i spillet", "starts and stops, even while in-game" },

            ["consent.title"] = new[] { "Lige en ting før du starter", "Quick heads-up" },
            ["consent.p1"] = new[] { "Novara trykker på taster for dig i Roblox-vinduet. Den går lidt, hopper og drejer kameraet, præcis som hvis du selv sad ved tastaturet.",
                                     "Novara presses keys for you in the Roblox window. It walks a bit, jumps and turns the camera, exactly like you would at the keyboard." },
            ["consent.p2"] = new[] { "Den rører ikke spillets filer og læser ikke noget fra spillet.",
                                     "It doesn't touch the game files and doesn't read anything from the game." },
            ["consent.p3"] = new[] { "Nogle spil har regler mod at stå AFK. Dem må du selv holde øje med.",
                                     "Some games have rules against AFK farming. Keeping to them is on you." },
            ["consent.ok"] = new[] { "Forstået", "Got it" },

            ["tray.show"] = new[] { "Vis Novara", "Show Novara" },
            ["tray.quit"] = new[] { "Afslut", "Quit" },
            ["tray.running"] = new[] { "Novara kører", "Novara is running" },
            ["tray.stopped"] = new[] { "Novara er stoppet", "Novara is stopped" },
            ["balloon.title"] = new[] { "Novara kører stadig", "Novara is still running" },
            ["balloon.body"] = new[] { "Den ligger her i systembakken. Klik på ikonet for at åbne den igen.",
                                       "It's down here in the tray. Click the icon to open it again." },

            ["log.ready"] = new[] { "Klar. Åbn Roblox og tryk Start.", "Ready. Open Roblox and hit Start." },
            ["log.started"] = new[] { "Startet", "Started" },
            ["log.stopped"] = new[] { "Stoppet efter {0} ({1} handlinger)", "Stopped after {0} ({1} actions)" },
            ["log.first"] = new[] { "Første runde klaret", "First round done" },
            ["log.count"] = new[] { "{0} handlinger indtil videre", "{0} actions so far" },
            ["log.waitRoblox"] = new[] { "Venter på at Roblox bliver åbnet", "Waiting for Roblox to open" },
            ["log.back"] = new[] { "Kører igen", "Back on track" },
            ["log.notFocused"] = new[] { "Roblox er ikke i front, og auto-skift er slået fra", "Roblox isn't in front and auto-switch is off" },
            ["log.focusFailed"] = new[] { "Kunne ikke skifte til Roblox, prøver igen", "Couldn't switch to Roblox, trying again" },
            ["log.noActions"] = new[] { "Du har slået alle handlinger fra", "You've turned off every action" },
            ["log.hotkey"] = new[] { "{0} er optaget af et andet program", "{0} is taken by another program" },
            ["log.lang"] = new[] { "Sprog skiftet til dansk", "Language set to English" },

            ["error"] = new[] { "Noget gik galt:", "Something went wrong:" },

            ["tab.actions"] = new[] { "Handlinger", "Actions" },
            ["tab.general"] = new[] { "Generelt", "General" },

            ["sec.autostop"] = new[] { "Auto-stop", "Auto-stop" },
            ["autostop"] = new[] { "Stop automatisk efter", "Stop automatically after" },
            ["autostop.hint"] = new[] { "Praktisk hvis du falder i søvn eller glemmer den", "Handy if you fall asleep or forget about it" },
            ["autostop.off"] = new[] { "Fra", "Off" },
            ["unit.h"] = new[] { "t", "h" },
            ["unit.min"] = new[] { "min", "min" },
            ["center.stopsIn"] = new[] { "stopper om {0}", "stops in {0}" },

            ["sec.hotkey"] = new[] { "Genvejstast", "Hotkey" },
            ["hotkey"] = new[] { "Start/stop-tast", "Start/stop key" },
            ["hotkey.hint"] = new[] { "Virker overalt, også inde i spillet", "Works everywhere, even in-game" },
            ["hotkey.press"] = new[] { "Tryk en tast…", "Press a key…" },
            ["hotkey.invalid"] = new[] { "Brug F-tast el. Ctrl/Alt", "Use an F-key or Ctrl/Alt" },
            ["log.hotkeySet"] = new[] { "Ny genvejstast: {0}", "New hotkey: {0}" },

            ["sec.notify"] = new[] { "Beskeder", "Notifications" },
            ["notify"] = new[] { "Giv mig besked", "Notify me" },
            ["notify.hint"] = new[] { "Når du bliver smidt ud, Roblox lukker, eller auto-stop slår til", "When you get kicked, Roblox closes or auto-stop kicks in" },
            ["webhook"] = new[] { "Discord (valgfrit)", "Discord (optional)" },
            ["webhook.hint"] = new[] { "Få beskeden på telefonen. Indsæt et webhook-link fra en af dine Discord-kanaler.",
                                       "Get the message on your phone. Paste a webhook link from one of your Discord channels." },
            ["webhook.test"] = new[] { "Test", "Test" },
            ["webhook.sending"] = new[] { "Sender…", "Sending…" },
            ["webhook.testMsg"] = new[] { "Novara: testbesked. Det virker.", "Novara: test message. It works." },
            ["log.webhookOk"] = new[] { "Testbesked sendt til Discord", "Test message sent to Discord" },
            ["log.webhookFail"] = new[] { "Kunne ikke sende til Discord. Tjek linket.", "Couldn't send to Discord. Check the link." },
            ["notify.closed"] = new[] { "Roblox lukkede kl. {0}. Novara venter på, at det bliver åbnet igen.",
                                        "Roblox closed at {0}. Novara is waiting for it to open again." },
            ["tab.alerts"] = new[] { "Beskeder", "Alerts" },
            ["tab.stats"] = new[] { "Statistik", "Stats" },
            ["sec.display"] = new[] { "Opstart og visning", "Startup and display" },
            ["startup"] = new[] { "Start med Windows", "Start with Windows" },
            ["startup.hint"] = new[] { "Åbner skjult i systembakken, når du tænder PC'en", "Opens hidden in the tray when you turn on your PC" },
            ["overlay"] = new[] { "Vis overlay i spillet", "Show in-game overlay" },
            ["overlay.hint"] = new[] { "Lille boks nederst i Roblox med tid og handlinger", "Small box at the bottom of Roblox with time and actions" },
            ["overlay.actions"] = new[] { "handlinger", "actions" },
            ["overlay.rejoining"] = new[] { "joiner igen…", "rejoining…" },
            ["sec.problems"] = new[] { "Når noget går galt", "When something goes wrong" },
            ["rejoin"] = new[] { "Join igen automatisk", "Rejoin automatically" },
            ["rejoin.hint"] = new[] { "Bliver du smidt ud, starter Novara det samme spil igen", "If you get kicked, Novara starts the same game again" },
            ["notify.kicked"] = new[] { "Du blev smidt ud af Roblox ({0}).", "You got kicked from Roblox ({0})." },
            ["reason.278"] = new[] { "inaktiv for længe", "idle for too long" },
            ["reason.277"] = new[] { "forbindelsen røg", "lost connection" },
            ["reason.267"] = new[] { "smidt ud af spillet", "kicked by the game" },
            ["reason.273"] = new[] { "logget ind et andet sted", "logged in somewhere else" },
            ["reason.other"] = new[] { "kode {0}", "code {0}" },
            ["log.rejoining"] = new[] { "Joiner igen (forsøg {0} af 5)…", "Rejoining (try {0} of 5)…" },
            ["log.rejoined"] = new[] { "Tilbage i spillet", "Back in the game" },
            ["log.rejoinFail"] = new[] { "Kunne ikke joine igen. Prøv selv.", "Couldn't rejoin. Try it yourself." },
            ["log.noPlace"] = new[] { "Ved ikke hvilket spil der skal joines", "Don't know which game to rejoin" },
            ["log.no273"] = new[] { "Joiner ikke igen, kontoen bruges et andet sted", "Not rejoining, the account is in use elsewhere" },
            ["log.startupFail"] = new[] { "Kunne ikke ændre opstart med Windows", "Couldn't change start with Windows" },
            ["stats.today"] = new[] { "I dag", "Today" },
            ["stats.week"] = new[] { "Denne uge", "This week" },
            ["stats.total"] = new[] { "I alt", "All time" },
            ["stats.longest"] = new[] { "Længste session", "Longest session" },
            ["stats.sessions"] = new[] { "Sessioner", "Sessions" },
            ["stats.actions"] = new[] { "Handlinger i alt", "Total actions" },
            ["stats.last7"] = new[] { "Sidste 7 dage", "Last 7 days" },
            ["notify.autostop"] =new[] { "Novara stoppede automatisk efter {0}.", "Novara stopped automatically after {0}." },

            // v1.4: profiler
            ["sec.profile"] = new[] { "Profil", "Profile" },
            ["profile.new"] = new[] { "+ Ny", "+ New" },
            ["profile.delete"] = new[] { "Slet profil", "Delete profile" },
            ["profile.hint"] = new[] { "Hver profil husker, hvilke handlinger der er slået til. Smart med én pr. spil.",
                                       "Each profile remembers which actions are on. Handy to have one per game." },
            ["profile.placeholder"] = new[] { "Navn, fx Pet Sim", "Name, e.g. Pet Sim" },
            ["profile.save"] = new[] { "Gem", "Save" },
            ["log.profile"] = new[] { "Profil: {0}", "Profile: {0}" },
            ["log.profileNew"] = new[] { "Ny profil: {0}", "New profile: {0}" },
            ["log.profileDel"] = new[] { "Slettede profilen {0}", "Deleted profile {0}" },

            // smart pause + strømspar
            ["smartpause"] = new[] { "Smart pause", "Smart pause" },
            ["smartpause.hint"] = new[] { "Holder pause, mens du selv bruger mus eller tastatur, og fortsætter 6 sek. efter",
                                          "Pauses while you use your mouse or keyboard and carries on 6 sec. after you stop" },
            ["lowpower"] = new[] { "Strømsparetilstand", "Low-power mode" },
            ["lowpower.hint"] = new[] { "Slår lyden fra i Roblox og kører det i Windows' effektivitetstilstand",
                                        "Mutes Roblox and runs it in Windows efficiency mode" },
            ["state.paused"] = new[] { "Pause", "Paused" },
            ["center.paused"] = new[] { "pause, du bruger PC'en", "paused, you're using your PC" },
            ["log.paused"] = new[] { "Pause, du bruger PC'en", "Paused, you're using your PC" },
            ["log.resumed"] = new[] { "Fortsætter", "Carrying on" },
            ["overlay.paused"] = new[] { "pause", "paused" },
            ["log.lowpower"] = new[] { "Strømspar slået til for Roblox", "Low-power mode on for Roblox" },

            // efter auto-stop
            ["afterstop"] = new[] { "Når den stopper", "When it stops" },
            ["afterstop.hint"] = new[] { "Du får 60 sekunder til at fortryde", "You get 60 seconds to cancel" },
            ["afterstop.none"] = new[] { "Intet", "Nothing" },
            ["afterstop.roblox"] = new[] { "Luk Roblox", "Close Roblox" },
            ["afterstop.sleep"] = new[] { "Dvale", "Sleep" },
            ["afterstop.shutdown"] = new[] { "Sluk PC", "Shut down" },
            ["power.roblox"] = new[] { "Roblox lukkes om {0}", "Closing Roblox in {0}" },
            ["power.sleep"] = new[] { "PC'en går i dvale om {0}", "PC goes to sleep in {0}" },
            ["power.shutdown"] = new[] { "PC'en slukker om {0}", "PC shuts down in {0}" },
            ["power.cancel"] = new[] { "Fortryd", "Cancel" },
            ["log.powerCancel"] = new[] { "Fortrudt, PC'en bliver tændt", "Cancelled, nothing will happen" },
            ["log.robloxClosed"] = new[] { "Lukkede Roblox", "Closed Roblox" },
            ["tray.cancelPower"] = new[] { "Fortryd nedtælling", "Cancel countdown" },

            // udseende + mini
            ["sec.theme"] = new[] { "Udseende", "Appearance" },
            ["theme"] = new[] { "Accentfarve", "Accent colour" },
            ["theme.hint"] = new[] { "Farven på knapper, kontakter og ringen", "Colour of buttons, switches and the ring" },
            ["theme.violet"] = new[] { "Lilla", "Violet" },
            ["theme.ocean"] = new[] { "Hav", "Ocean" },
            ["theme.mint"] = new[] { "Mint", "Mint" },
            ["theme.rose"] = new[] { "Rosa", "Rose" },
            ["theme.amber"] = new[] { "Rav", "Amber" },
            ["mini"] = new[] { "Minitilstand", "Mini mode" },
            ["mini.hint"] = new[] { "Lille vindue, der altid ligger øverst. Dobbeltklik for at åbne igen.",
                                    "Small window that stays on top. Double-click it to go back." },
            ["mini.open"] = new[] { "Åbn", "Open" },
            ["mini.stopped"] = new[] { "stoppet", "stopped" },
            ["tip.mini"] = new[] { "Minitilstand", "Mini mode" },
            ["tip.expand"] = new[] { "Åbn hele vinduet", "Open full window" },
            ["tray.mini"] = new[] { "Minitilstand", "Mini mode" },
            ["tray.profile"] = new[] { "Profil", "Profile" },

            // præstationer
            ["sec.achievements"] = new[] { "Præstationer", "Achievements" },
            ["ach.count"] = new[] { "{0} af {1}", "{0} of {1}" },
            ["ach.unlocked"] = new[] { "Præstation låst op: {0}", "Achievement unlocked: {0}" },
            ["ach.when"] = new[] { "Låst op {0}", "Unlocked {0}" },
            ["unit.days"] = new[] { "dage", "days" },
            ["ach.first"] = new[] { "Første skridt", "First steps" },
            ["ach.first.d"] = new[] { "Gennemfør din første session", "Finish your first session" },
            ["ach.hour1"] = new[] { "Varmet op", "Warmed up" },
            ["ach.hour1.d"] = new[] { "1 time AFK i alt", "1 hour AFK in total" },
            ["ach.hour10"] = new[] { "Dedikeret", "Dedicated" },
            ["ach.hour10.d"] = new[] { "10 timer AFK i alt", "10 hours AFK in total" },
            ["ach.hour100"] = new[] { "Legende", "Legend" },
            ["ach.hour100.d"] = new[] { "100 timer AFK i alt", "100 hours AFK in total" },
            ["ach.night"] = new[] { "Nattevagt", "Night shift" },
            ["ach.night.d"] = new[] { "Én session på 8 timer", "One session of 8 hours" },
            ["ach.actions"] = new[] { "Travl", "Busy bee" },
            ["ach.actions.d"] = new[] { "10.000 handlinger i alt", "10,000 actions in total" },
            ["ach.comeback"] = new[] { "Comeback", "Comeback" },
            ["ach.comeback.d"] = new[] { "Kom ind igen efter et kick", "Get back in after a kick" },
            ["ach.unkickable"] = new[] { "Urokkelig", "Unkickable" },
            ["ach.unkickable.d"] = new[] { "Join igen 5 gange", "Rejoin 5 times" },
            ["ach.streak"] = new[] { "Stamgæst", "Regular" },
            ["ach.streak.d"] = new[] { "AFK 7 dage i træk", "AFK 7 days in a row" },
        };

        public static string T(string key)
        {
            if (!Strings.TryGetValue(key, out var v)) return key;
            return Lang == "da" ? v[0] : v[1];
        }

        public static string T(string key, params object[] args) => string.Format(T(key), args);

        /// <summary>Skift sprog. Alle {DynamicResource s.*} i XAML opdateres med det samme.</summary>
        public static void Apply(string lang)
        {
            Lang = lang == "da" ? "da" : "en";
            var res = Application.Current.Resources;
            foreach (var kv in Strings)
                res["s." + kv.Key] = Lang == "da" ? kv.Value[0] : kv.Value[1];
        }
    }
}
