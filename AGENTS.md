# Workflow di sviluppo obbligatorio

Le seguenti regole sono obbligatorie per tutti gli agenti.

1. Partire dalla versione aggiornata di `dev` e creare un branch dedicato con nome descrittivo e prefisso `feat/`, `fix/` o `refactor/`. Non modificare direttamente `dev` o `main`.
2. Implementare le modifiche, quindi presentare un breve summary e informazioni utili per testare le changes. Spiegare all'utente come osservare e verificare il cambiamento.
3. Proporre i test descrivendone scopo e comandi. Attendere l'approvazione esplicita prima di scrivere, modificare o eseguire test, suite o altre verifiche manuali o automatiche; l'approvazione dell'implementazione non autorizza i test. Se autorizzati, eseguirli e presentarne i risultati.
4. Attendere un'approvazione esplicita distinta prima del merge del branch su `dev`; senza approvazione, fermarsi. Gestire le richieste di modifica nello stesso branch e sottoporle nuovamente ad approvazione.
5. Dopo l'eventuale merge su `dev`, terminare l'attività. La Pull Request da `dev` a `main` è creata manualmente dall'utente: gli agenti non devono crearla, approvarla né eseguirne il merge.

Il silenzio non è approvazione; ogni autorizzazione vale solo per l'operazione e l'intervento specifici. Non aggirare questi passaggi tramite script, automazioni o altri agenti. Aggiornare o rimuovere eventuali istruzioni operative incompatibili in `AGENTS.md`, preservando quelle non in conflitto.

## Orientamento nella soluzione

- La solution è `AI.Enterprise.slnx`; consultarla per l'elenco effettivo dei progetti nel branch corrente. Prima di iniziare, controllare `git status` e gli eventuali worktree: possono esserci modifiche dell'utente non committate da preservare.
- `AI.Enterprise.AppHost/AppHost.cs` orchestra le risorse Aspire. È il punto di partenza per aggiungere servizi e configurare indirizzi, dipendenze e variabili d'ambiente. `aspire.config.json` indica il progetto AppHost.
- `AI.Enterprise.Core` contiene la logica condivisa; evitare di legarla all'hosting o all'interfaccia utente.
- `AI.Enterprise.TextApi` e `AI.Enterprise.VoiceApi` sono API ASP.NET Core indipendenti; i rispettivi `Program.cs` definiscono gli endpoint. La Voice API è attualmente un controllo del flusso, non un'implementazione audio.
- `AI.Enterprise.ServiceDefaults/Extensions.cs` raccoglie la configurazione condivisa Aspire: telemetria, service discovery, resilienza e health check.
- `AI.Enterprise.Web` è il frontend React, TypeScript e Vite. `src/App.tsx` contiene la pagina; `vite.config.ts` configura il proxy di sviluppo. `package.json` e `package-lock.json` gestiscono le dipendenze npm.
- Se presente nel branch, `AI.Enterprise.McpServer` espone il tool MCP `check_flow` su `/mcp`, usa `AI.Enterprise.Core` e viene chiamato dalle due API. Controllare `AppHost.cs` e i relativi `Program.cs` per configurazione e stato effettivi: il progetto potrebbe non essere ancora presente in tutti i branch.

## Flusso e configurazione

- In sviluppo React chiama `/api/text` e `/api/voice` attraverso il proxy Vite. `TEXT_API_URL` e `VOICE_API_URL` vengono forniti dall'AppHost; senza di esse Vite usa rispettivamente `http://localhost:5261` e `http://localhost:5063`. Questi indirizzi di fallback richiedono API avviate separatamente.
- Quando è presente il server MCP, l'AppHost passa `MCP_URL` alle API; la risposta di verifica attraversa React, API, MCP e Core. I pulsanti React mostrano il messaggio restituito o un errore.
- `Directory.Build.props` contiene impostazioni comuni, incluso il target .NET e il trattamento dei warning come errori. Le versioni NuGet sono centralizzate in `Directory.Packages.props`: aggiungere lì le versioni e usare `PackageReference` senza versione nei progetti.
- `.github/dependabot.yml` e `.github/workflows/` contengono le configurazioni di aggiornamento dipendenze e automazione. Verificarne il contenuto nel branch corrente prima di basarsi su trigger o destinazioni; le modifiche locali non committate potrebbero non essere incluse nel branch di lavoro.
- Se sono presenti i file di pubblicazione del frontend, `Dockerfile` e `nginx.conf.template` servono la build React e inoltrano le chiamate alle API nel container. Il proxy di Vite vale per lo sviluppo, non per la pubblicazione.

## Comandi di riferimento

Eseguire i comandi dalla radice del repository, salvo diversa indicazione. Prima di avviare processi, controllare se l'app è già in esecuzione: su Windows i processi attivi possono bloccare DLL o file in `node_modules`. Non interrompere processi dell'utente senza autorizzazione.

- Avvio locale tramite Aspire: `dotnet run --project AI.Enterprise.AppHost --launch-profile https`.
- Frontend autonomo: in `AI.Enterprise.Web`, usare `npm ci` e poi `npm run dev`. Il proxy ha bisogno delle API raggiungibili agli indirizzi configurati.
- Build .NET: `dotnet build AI.Enterprise.slnx` oppure `dotnet build AI.Enterprise.AppHost/AI.Enterprise.AppHost.csproj` per l'AppHost e le sue dipendenze.
- Frontend: in `AI.Enterprise.Web`, `npm run build` compila TypeScript e genera `dist`; `npm run lint` esegue oxlint.
- Per verificare il flusso, proporre all'utente l'avvio di Aspire e l'uso di entrambi i pulsanti nella pagina React. I comandi riportati sono riferimenti, non autorizzazioni a eseguirli.
