# Georgia Tech Library – Marketplace

Semesterprojekt i to fag:

- **Udvikling af store systemer** (Developing Large Systems)
- **Systemintegration**

Casen er en online markedsplads, hvor studerende kan købe og sælge nye og brugte studiebøger.

Dette repo implementerer to krav fra opgaven:

1. **Add book for sale**: en studerende sætter én eller flere bøger til salg via et synkront REST-kald. Resten af systemet får besked asynkront via messaging (eventual consistency).
2. **Search for a book**: en search service med REST-interface, der viser titel og antal eksemplarer på lager. Den har sin egen læse-optimerede database (Redis), som opdateres via beskeder.

Desuden er der et lille **warehouse**, der ejer lagertallet, samt simpel **authentication (JWT)**, **health checks**, **Docker**, **CI** og en **loadtest**, der dokumenterer de ikke-funktionelle krav.

---

## Arkitektur

```mermaid
flowchart LR
    client([Browser])
    GW[web: nginx<br/>frontend + API gateway<br/>:8080]

    subgraph Listing[ListingService]
        L[REST API<br/>login + opslag]
        LDB[(listing-db<br/>Postgres)]
    end

    subgraph Warehouse[WarehouseService]
        W[Lager-logik<br/>+ REST API]
        WDB[(warehouse-db<br/>Postgres)]
    end

    subgraph Search[SearchService ×3]
        LB[nginx<br/>load balancer]
        S[REST API]
        R[(Redis 8<br/>søgeindex)]
    end

    MQ{{RabbitMQ<br/>bookstore.events}}

    client --> GW
    GW -- "POST /api/listings (synkront)" --> L
    L --> LDB
    LDB -. "outbox → BookListed /<br/>BookListingWithdrawn" .-> MQ
    MQ -. asynkront .-> W
    W --> WDB
    WDB -. "outbox → StockChanged" .-> MQ
    MQ -. asynkront .-> S
    S --> R
    GW -- "GET /api/books/search" --> LB --> S
```

| Service | Ansvar | Database | Port |
|---|---|---|---|
| **ListingService** | Login (udsteder JWT), opret og træk opslag tilbage | Postgres `listing-db` | 5001 |
| **WarehouseService** | Ejer lagertallet pr. opslag og pr. ISBN, justering af lager | Postgres `warehouse-db` | 5002 |
| **SearchService** (3 instanser) | Søgning i titler, viser antal nye/brugte på lager | Redis 8 (Query Engine) | 5003 (via nginx) |
| **web** (nginx) | Frontend til demo + API gateway, der sender `/api/...` videre til den rigtige service | – | **8080** |
| RabbitMQ | Service bus (topic-exchange `bookstore.events`) | – | 15672 (management UI) |

**Database per service:** ingen service læser i en andens database. Al kommunikation mellem services sker asynkront via RabbitMQ. Kun klienten taler synkront (REST) med services.

### Strømmen, når en bog sættes til salg

1. Klienten kalder `POST /api/listings` med et JWT.
2. ListingService gemmer opslagene **og** en `BookListed`-besked pr. opslag i outbox-tabellen, i **én transaktion**. Svaret `201 Created` kommer med det samme.
3. ListingService' outbox-worker sender beskederne til RabbitMQ.
4. WarehouseService modtager `BookListed`, opdaterer lageret, tæller versionen for ISBN'et én op og lægger en `StockChanged` i sin egen outbox (igen i én transaktion).
5. SearchService modtager `StockChanged` og opdaterer bogen i Redis.

Herefter kan bogen findes ved søgning. For én bog tog hele kæden ca. 0,8 sekund i test (se [Resultater](#resultater-fra-loadtest)).

---

## Kom i gang

**Krav:** Docker Desktop. .NET 10 SDK er kun nødvendigt, hvis du vil køre tests eller udvikle lokalt.

Start hele systemet:

```powershell
docker compose up -d --build
```

Se, at alt er sundt (alle services skal stå som `healthy`):

```powershell
docker compose ps
```

**Åbn http://localhost:8080** for at bruge systemet gennem websiden (se [Demo til eksamen](#demo-til-eksamen)).

Vil du kalde API'et direkte, så brug [docs/demo.http](docs/demo.http). Det er en trin-for-trin demo med login, opret bøger, søg, justér lager, træk tilbage og health. Filen kan køres direkte fra VS Code (REST Client), Rider eller Visual Studio.

RabbitMQ' management-UI ligger på http://localhost:15672 (bruger `gtl`, kodeord `gtl`). Her kan du se køer, beskeder og dead-letter-køer.

Stop systemet (tilføj `-v` for også at slette data):

```powershell
docker compose down
```

### Demo til eksamen

Websiden på http://localhost:8080 ([frontend/](frontend)) er lavet til at vise systemet frem. Den er skrevet i ren HTML og JavaScript uden framework eller byggetrin, og den kalder kun det samme REST-API som alle andre klienter. Foran den står en nginx ([deploy/web.conf](deploy/web.conf)), der fungerer som **API gateway**: browseren kender kun én adresse, og `/api/listings` sendes til ListingService, `/api/stock` til WarehouseService og `/api/books` til Search-load-balanceren.

Forslag til forløb (ca. 5 minutter):

1. **Systemstatus.** Den grønne linje øverst viser health for de tre services. Hold musen over en service for at se dens checks (Postgres/Redis og RabbitMQ).
2. **Søg** efter "intro algo". Vis svartiden (få ms) og `instans …`. Søg igen et par gange: instansen skifter, fordi nginx fordeler kaldene på de 3 Search-instanser.
3. **Log ind som `alice`** (hurtigknap), gå til **Sælg bøger**, tryk **Udfyld eksempelbøger** og **Sæt til salg**. Tidslinjen viser:
   - *Gemt*: det synkrone REST-kald (få ms).
   - *Kan nu findes ved søgning*: tiden, før bøgerne er nået gennem outbox → RabbitMQ → Warehouse → RabbitMQ → Search. Det er **eventual consistency**, målt live.
4. **Validering.** Skriv et ugyldigt ISBN (fx `123`) og antal `0`. Fejlene vises ved de rigtige felter, direkte fra API'ets ProblemDetails.
5. **Træk tilbage.** Åbn **Mine opslag** og træk en bog tilbage. Slå *Auto-opdatér* til i søgningen og se antallet falde et øjeblik efter.
6. **Roller.** Log ind som `librarian`, sæt nye bøger til salg og **justér lager** under *Mine opslag*. En student har ikke den knap, og API'et svarer `403`, hvis man prøver alligevel.
7. **RabbitMQ.** Åbn http://localhost:15672 (gtl/gtl) → *Queues*. Vis køerne og deres dead-letter-køer.

### Kør i Rider

Åbn `GeorgiaTechLibrary.slnx` i Rider. Der er tre måder at køre på.

**A. Alt i Docker, uden debugger.** Højreklik på `docker-compose.yml` → **Run**, eller kør `docker compose up -d --build` i Riders terminal. Du redigerer koden i Rider og genstarter med `--build` efter ændringer.

**B. Debug i Docker, med breakpoints (anbefalet på Windows med Smart App Control).**

1. Gå til **Run → Edit Configurations → + → Docker → Docker-compose**.
2. Vælg `docker-compose.yml` som compose-fil og kald konfigurationen "Marketplace (Docker)".
3. Vælg den og tryk **Debug** (Shift+F9).

Rider bygger koden, lægger den ind i containerne og hænger debuggeren på, så breakpoints rammer inde i containeren. Det kaldes "fast mode", og derfor har Dockerfiles stadierne `base`/`build`/`publish`/`final`. Koden kører i Linux, så Windows' Smart App Control blander sig ikke.

**C. Services direkte på Windows, med debugger.**

1. Stop app-containerne, så port 5001–5003 er ledige, og start kun infrastrukturen:

   ```powershell
   docker compose stop listing warehouse search search-lb
   ```
   ```powershell
   docker compose up -d rabbitmq listing-db warehouse-db redis
   ```

2. Lav en samlet run-konfiguration: **Run → Edit Configurations → + → Compound**. Kald den "Alle services" og tilføj `ListingService: http`, `WarehouseService: http` og `SearchService: http`.
3. Vælg "Alle services" og tryk **Debug**. Services starter på http://localhost:5001, 5002 og 5003, så [docs/demo.http](docs/demo.http) virker uændret.

Til sidst går du tilbage til alt-i-Docker med `docker compose up -d`.

> **Windows Smart App Control:** er den slået til, blokerer Windows de nybyggede DLL-filer ved måde C med fejlen *"An Application Control policy has blocked this file"*. Brug i så fald måde B. Unit tests i Rider virker uanset. Smart App Control kan kun slås til igen ved at nulstille Windows, så slå den ikke fra uden at overveje det.

### Demo-brugere

| Brugernavn | Kodeord | Rolle |
|---|---|---|
| `alice` | `Passw0rd!` | Student |
| `bob` | `Passw0rd!` | Student |
| `librarian` | `Passw0rd!` | Librarian |

Kun hash'ede kodeord (PBKDF2) ligger i [appsettings.json](src/ListingService/appsettings.json).

---

## API

| Metode | URL | Auth | Beskrivelse |
|---|---|---|---|
| `POST` | `:5001/api/auth/token` | – | Login → `{ accessToken, tokenType, expiresAt }` |
| `POST` | `:5001/api/listings` | JWT | Sæt 1–50 bøger til salg (atomisk). Sælger = brugeren i tokenet |
| `GET` | `:5001/api/listings/mine` | JWT | Egne opslag |
| `GET` | `:5001/api/listings/{id}` | JWT | Ét af egne opslag |
| `DELETE` | `:5001/api/listings/{id}` | JWT | Træk opslag tilbage (idempotent) |
| `GET` | `:5002/api/stock/books/{isbn13}` | – | Warehouse' egen visning af lager for en bog |
| `PUT` | `:5002/api/stock/{listingId}` | JWT, rolle `Librarian` | Sæt antal, f.eks. ved ny leverance |
| `GET` | `:5003/api/books/search?q=&page=&pageSize=` | – | Søg i titler. Viser kun bøger på lager |
| `GET` | `:500x/health` | – | Health for service og afhængigheder (JSON) |

Eksempel på søgning:

```
GET http://localhost:5003/api/books/search?q=intro algo
```
```json
{
  "query": "intro algo", "page": 1, "pageSize": 20, "total": 1,
  "results": [
    { "isbn": "9780262033848", "title": "Introduction to Algorithms", "author": "Cormen et al.", "newCount": 5, "usedCount": 2 }
  ]
}
```

### Validering ved oprettelse

| Felt | Regel |
|---|---|
| ISBN | ISBN-10 eller ISBN-13 med korrekt kontrolciffer. Bindestreger er tilladt. Gemmes altid som ISBN-13, så samme bog genkendes uanset format |
| Titel | Påkrævet, max 300 tegn |
| Forfatter | Påkrævet, max 200 tegn |
| Stand | `New` eller `Used` |
| Pris | 0,01–100.000 |
| Antal | 1–100 |
| Bøger pr. request | 1–50 |

Fejl giver `400` med en ProblemDetails-besked pr. felt.

---

## Designbeslutninger (til rapporten)

### Eventual consistency og messaging
- **RabbitMQ** med det officielle `RabbitMQ.Client`, uden framework, så exchanges, køer og acks er synlige i koden ([BuildingBlocks/Messaging](src/BuildingBlocks/Messaging)).
- Én **topic-exchange** `bookstore.events`. Routing keys: `book.listed`, `book.withdrawn`, `stock.changed`.
- Hver service deklarerer selv sine køer ved opstart (idempotent), så der er ingen manuel opsætning.

### Transactional outbox
Problemet: gemmer man i databasen og sender *derefter* til RabbitMQ, kan servicen crashe imellem. Så er data gemt, men ingen får det at vide (eller omvendt).

Løsningen ([OutboxPublisher.cs](src/BuildingBlocks/Outbox/OutboxPublisher.cs)) fungerer sådan:
- Beskeden gemmes i tabellen `outbox_messages` i **samme transaktion** som data.
- En baggrundsworker sender den med *publisher confirms* og markerer den først som sendt, når RabbitMQ har bekræftet.
- `FOR UPDATE SKIP LOCKED` gør, at flere instanser af samme service kan køre workeren samtidig.

Resultatet er **at-least-once**-levering, så alle modtagere skal være idempotente.

### Idempotens og rækkefølge
- **Warehouse** bruger `listingId` som naturlig nøgle. En dublet af `BookListed` ignoreres. Kommer `BookListingWithdrawn` *før* `BookListed`, gemmes en **tombstone**, så den sene `BookListed` ignoreres ([StockService.cs](src/WarehouseService/Domain/StockService.cs)).
- **`StockChanged` bærer absolut tilstand + version**, ikke et delta: `{ isbn, title, author, newCount, usedCount, version }`. Search overskriver kun, hvis versionen er nyere ([VersionPolicy.cs](src/SearchService/Search/VersionPolicy.cs)). Dubletter og forkert rækkefølge er derfor harmløse.
- **Samtidighed:** versionen er også et optimistic concurrency token i Warehouse. To samtidige ændringer af samme ISBN kan ikke begge vinde; den ene rulles tilbage og prøves igen. I Redis bruges en betinget transaktion (`WATCH`-princippet) af samme grund, fordi tre Search-instanser deler køen (*competing consumers*).

### Fejlhåndtering: dead-letter queue
- Consumers bruger manuel ack. Kaster håndteringen en fejl, afvises beskeden og havner i `<kø>.dlq` (f.eks. `warehouse.listing-events.dlq`), hvor den kan inspiceres og genafspilles fra management-UI'et.
- En "giftig" besked blokerer derfor ikke køen.

### Search: læsemodel i Redis
- Hver bog er en Redis-hash `book:{isbn}`.
- **Redis Query Engine** har et *omvendt index* på titlen (ord → bøger). Et opslag tager derfor samme tid, uanset om der er 100 eller 10 millioner bøger. Det er kravet "max 1 sekund uanset antal bøger".
- **Søgesemantik:** hvert ord matcher starten af et ord i titlen, og alle ord skal matche. "intro algo" finder "Introduction to Algorithms". Kun bøger med mindst 1 på lager vises.
- **Sikkerhed:** brugerens input renses til bogstaver og tal, så det ikke kan injicere query-syntaks ([SearchQueryBuilder.cs](src/SearchService/Search/SearchQueryBuilder.cs)).
- **Paginering** (max 50 pr. side) holder svarets størrelse og dermed svartiden begrænset.

### Authentication
- ListingService udsteder et **JWT** (HMAC-SHA256) ved login. Alle services validerer med den samme delte nøgle.
- **Identitet fra token, ikke fra input:** sælgeren tages fra tokenets `sub`, aldrig fra request-body. Man kan ikke sælge i andres navn.
- Kun rollen `Librarian` må justere lager. Andre sælgeres opslag giver `404`, så man ikke kan gætte id'er.
- Kodeord hashes med PBKDF2 (100.000 iterationer, salt) og sammenlignes i konstant tid. Et ukendt brugernavn tager lige så lang tid som et forkert kodeord.

### Skalering og trafikspidser
- **Search er stateless**, så den skaleres horisontalt: 3 instanser bag nginx (round-robin). Svar-headeren `X-Instance` viser, hvilken instans der svarede. Skalér med:

  ```powershell
  docker compose up -d --scale search=5
  ```

  Load balanceren finder selv de nye instanser (nginx slår navnet op hvert 5. sekund).
- **Køen virker som buffer:** kommer der mange nye bøger på én gang, hober beskederne sig op i RabbitMQ i stedet for at vælte Warehouse og Search. De behandles i det tempo, der er kapacitet til.

### Health monitoring
- `GET /health` på hver service tjekker egne afhængigheder (Postgres/Redis og RabbitMQ). Den returnerer `200` eller `503` med JSON pr. check og svartid.
- Docker bruger dem som healthchecks, så en service først betragtes som klar, når dens afhængigheder er det.

---

## Tests, loadtest og CI

### Unit tests

```powershell
dotnet test
```

47 tests ([tests/Marketplace.Tests](tests/Marketplace.Tests)) dækker:
- ISBN-validering og -normalisering, validering af requests og password-hashing.
- **Warehouse' idempotens- og ordensregler** mod en rigtig (in-memory SQLite) database: dubletter, tombstones, "første titel vinder", versioner og nye/brugte tællinger.
- Search' query-bygning (inkl. at query-syntaks i input fjernes) og versionsreglen.

### Loadtest (k6)
[loadtest/search.js](loadtest/search.js) kører i Docker mod det kørende system:

```powershell
docker compose --profile loadtest run --rm k6
```

Testen gør følgende:
1. **Setup:** logger ind, tilføjer 200 bøger via det rigtige API og måler, hvor lang tid der går, før de kan findes ved søgning (eventual consistency).
2. **Jævn last:** 1000 søgninger pr. minut i 2 minutter.
3. **Semesterstart-spike:** op til 10.000 pr. minut (10×) i 1 minut og ned igen.
4. **Fejler automatisk,** hvis p95-svartiden > 1 sekund eller mere end 1 % af requests fejler.

#### Resultater fra loadtest

Målt lokalt på Docker Desktop (Windows), 3 Search-instanser:

| Måling | Krav | Resultat |
|---|---|---|
| Jævn last | 1000 req/min | ✅ 1000 req/min i 2 min |
| Spike (semesterstart) | Klare trafikspidser | ✅ op til 10.000 req/min, 0 fejl |
| Svartid p95, jævn last | < 1 s | ✅ **2,4 ms** |
| Svartid p95, spike | < 1 s | ✅ **2,1 ms** |
| Fejlrate | < 1 % | ✅ 0 % (17.510 requests) |
| Eventual consistency: 200 bøger fra `POST` til søgbare | – | 2,3 s (én enkelt bog: ca. 0,8 s) |

Svartiden ligger 400× under kravet. Dermed er der god plads til flere bøger og mere trafik. Tiden til eventual consistency skyldes primært, at outbox-workerne i både Listing og Warehouse tjekker for nye beskeder hvert 250 ms. Den kan sænkes, f.eks. ved at vække workeren straks efter et gem.

### CI (GitHub Actions)
[.github/workflows/ci.yml](.github/workflows/ci.yml) kører ved hvert push og pull request:
- Bygger og kører alle unit tests og gemmer testresultaterne.
- Bygger Docker-images for alle tre services.

---

## Projektstruktur

```
src/
  Contracts/          Beskedformater (events) delt mellem services
  BuildingBlocks/     Fælles infrastruktur: RabbitMQ, outbox, JWT, health, migrations
  ListingService/     Add book for sale + login
  WarehouseService/   Lager (source of truth for antal)
  SearchService/      Søgning, Redis-læsemodel
tests/Marketplace.Tests/
frontend/             Webside til demo (HTML/CSS/JS)
deploy/web.conf       nginx: serverer frontend + API gateway
deploy/nginx.conf     Load balancer foran Search
loadtest/search.js    k6-loadtest
docs/demo.http        Demo-requests
docker-compose.yml
```

Databaseskemaer oprettes med **EF Core migrations**, der køres automatisk ved opstart. En ny migration laves med:

```powershell
dotnet ef migrations add <Navn> -p src/WarehouseService -o Data/Migrations
```

---

## Afgrænsninger og forbedringer (til rapporten)

| Område | Nu | Forbedring |
|---|---|---|
| Identitet | Demo-brugere i config, delt HMAC-nøgle, ingen refresh tokens | Separat identity provider (f.eks. Keycloak / Entra ID) med OpenID Connect, asymmetriske nøgler (RS256), så services kun kan *validere* og ikke *udstede*, refresh tokens og en API gateway |
| Hemmeligheder | Dev-nøgler og -kodeord i `appsettings.json`/compose | Secrets manager (Docker/K8s secrets, Azure Key Vault) |
| Kontrakter | Delt `Contracts`-bibliotek | Versionerede kontrakter eller schema registry, så services kan deployes uafhængigt |
| Katalog | Første titel for et ISBN vinder | Opslag i en ISBN-database (f.eks. Open Library) og et rigtigt katalog |
| Søgning | Ord-/præfiks-match i titel | Fuzzy search (stavefejl), søgning i forfatter og ISBN, sortering |
| Genopbygning | Mister Redis sine data, opdateres en bog først ved næste ændring | Endpoint/job i Warehouse, der genudsender `StockChanged` for alle bøger (replay) |
| Ordrer | Ikke bygget | Order service, der publicerer `OrderApproved`, så Warehouse trækker fra lageret. Modellen understøtter det allerede |
| Outbox-oprydning | Sendte beskeder bliver liggende | Periodisk sletning af gamle, sendte beskeder |
| Load balancer | nginx med DNS-opslag hvert 5. sekund | Kubernetes Service / service discovery og autoscaling på CPU eller kølængde |
| Overvågning | `/health` pr. service | Prometheus + Grafana (metrics, kølængder), centraliseret logging og distributed tracing (OpenTelemetry) |
| Tests | Unit tests | Integrationstests med Testcontainers (rigtig Postgres, RabbitMQ og Redis) |
