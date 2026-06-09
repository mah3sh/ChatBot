# RAG Chatbot

A production-oriented **Retrieval-Augmented Generation (RAG)** chatbot. Upload PDF/TXT documents, then ask questions and get answers grounded in their content, streamed token-by-token. Built with **.NET 8** (Clean Architecture), **React + Vite**, and **Azure** (OpenAI, AI Search, Blob Storage, SQL).

---

## Features

- 🔐 **JWT authentication** (register / login) backed by ASP.NET Identity
- 📄 **Document ingestion** — upload PDF/TXT → chunk → embed → index (runs in the background)
- 🔎 **Vector retrieval** via Azure AI Search (HNSW index, 1536-dim embeddings)
- 💬 **Streaming chat** over Server-Sent Events (token-by-token)
- 🧵 **Multi-turn conversations** persisted in SQL Server
- 🏗️ **Clean Architecture** — Domain / Application / Infrastructure / API
- 🐳 **Dockerized** local run (DB + API + frontend)
- ☁️ **Bicep IaC** for full Azure provisioning
- ✅ **13 tests** (unit + integration)

---

## Architecture

```
┌──────────────┐     ┌─────────────────────────────────────┐     ┌──────────────────┐
│  React + Vite │────▶│  ASP.NET Core 8 API                 │────▶│  Azure OpenAI     │
│  (chat UI)    │ SSE │  ┌────────────┐  ┌────────────────┐ │     │  gpt-4o + ada-002 │
└──────────────┘     │  │ ChatService│  │ DocumentService│ │     └──────────────────┘
                     │  └────────────┘  └────────────────┘ │     ┌──────────────────┐
                     │         │               │           │────▶│  Azure AI Search  │
                     │  ┌──────▼───────────────▼─────────┐ │     │  (vector index)   │
                     │  │  EF Core (SQL Server)           │ │     └──────────────────┘
                     │  └─────────────────────────────────┘ │     ┌──────────────────┐
                     └─────────────────────────────────────┘────▶│  Azure Blob       │
                                                                  │  (documents)      │
                                                                  └──────────────────┘
```

**RAG pipeline:** upload → buffer to memory → store in Blob → extract text (PdfPig for PDF) → chunk (800 words, 100 overlap) → embed each chunk (ada-002) → index in AI Search. On query: embed question → vector search top-K → build grounded prompt → stream completion from gpt-4o.

---

## Tech Stack

| Layer | Technology |
|---|---|
| Backend | ASP.NET Core 8, EF Core 8, ASP.NET Identity |
| Frontend | React 19, TypeScript, Vite |
| Database | SQL Server 2022 |
| AI | Azure OpenAI (`gpt-4o` chat, `text-embedding-ada-002` embeddings) |
| Search | Azure AI Search (vector / HNSW) |
| Storage | Azure Blob Storage |
| PDF parsing | UglyToad.PdfPig |
| Tests | xUnit, Moq, FluentAssertions |
| IaC | Bicep |

---

## Prerequisites

To run **locally with Docker** (recommended), you need:

| Tool | Version | Notes |
|---|---|---|
| **Docker Desktop** | latest | Provides the SQL Server, API, and frontend containers |
| **An Azure subscription** | — | With the resources below provisioned |

To provision Azure or run the backend without Docker, you additionally need:

| Tool | Version |
|---|---|
| **.NET SDK** | 8.0+ |
| **Node.js** | 20.19+ (Vite 8 requirement) |
| **Azure CLI** (`az`) | latest — for Bicep deployment |

### Required Azure resources

The app talks to live Azure services. Provision them from scratch with the included Bicep (`infra/main.bicep`), or use existing ones. You need:

- **Azure OpenAI** with two deployments: a chat model named **`gpt-4o`** and an embedding model named **`text-embedding-ada-002`**
- **Azure AI Search** (Basic tier or higher)
- **Azure Storage Account** with a blob container
- *(SQL Server runs locally in Docker — no Azure SQL needed for local dev)*

> **Provision everything via Bicep:**
> ```bash
> az group create -n rg-ragchatbot-dev -l eastus
> az deployment group create -g rg-ragchatbot-dev \
>   -f infra/main.bicep -p infra/params.dev.json \
>   -p sqlAdminPassword='<a-strong-password>'
> ```

---

## Configuration

Create a **`.env`** file in the project root (it's gitignored). The Docker Compose stack reads these:

```dotenv
# JWT signing key — any random string, min 32 chars. Generate with: openssl rand -base64 32
JWT_KEY=<your-random-secret>

# Azure OpenAI — from Portal → AOAI resource → Keys and Endpoint
AZURE_OPENAI_ENDPOINT=https://<your-aoai>.openai.azure.com/
AZURE_OPENAI_API_KEY=<your-aoai-key>

# Azure Blob Storage — from Portal → Storage Account → Access keys → Connection string
AZURE_STORAGE_CONNECTION_STRING=DefaultEndpointsProtocol=https;AccountName=<acct>;AccountKey=<key>;EndpointSuffix=core.windows.net

# Azure AI Search — from Portal → Search service → Overview (URL) and Keys (admin key)
AZURE_SEARCH_ENDPOINT=https://<your-search>.search.windows.net
AZURE_SEARCH_API_KEY=<your-search-admin-key>
```

> The chat/embedding **deployment names** (`gpt-4o`, `text-embedding-ada-002`) and other non-secret settings live in `docker-compose.yml` and `src/ChatBot.API/appsettings.json`. If your Azure deployments are named differently, update `AzureOpenAI__ChatDeployment` / `AzureOpenAI__EmbeddingDeployment` in `docker-compose.yml`.

---

## Running locally (Docker — recommended)

From the project root, with `.env` populated:

```bash
docker compose up --build -d
```

This builds and starts three containers:
1. **SQL Server 2022** (waits until healthy)
2. **API** (.NET 8) — applies EF Core migrations on startup
3. **Frontend** (React build served by Nginx)

### Access the app

| Service | URL |
|---|---|
| **Chat UI** | http://localhost:5174 |
| **API** | http://localhost:5001 |
| **Health check** | http://localhost:5001/health |

> **Note on ports:** the stack uses **5174** (frontend), **5001** (API), and **1434** (SQL) on the host to avoid common conflicts (macOS AirPlay on 5000, other projects on 5173/1433). Internally the containers still use 8080 and 1433.

### Try it

1. Open http://localhost:5174 and **register** an account.
2. Switch to the **Docs** tab and upload a **PDF or TXT** file.
3. Wait for its status to reach **Indexed**.
4. Ask a question about the document — the answer streams back, grounded in your content.

### Common commands

```bash
docker compose logs -f api          # tail API logs
docker compose up --build -d api    # rebuild only the API after a backend change
docker compose up --build -d frontend  # rebuild only the frontend
docker compose stop                 # stop containers (keep them)
docker compose down                 # stop & remove containers + network (keeps DB volume)
docker compose down -v              # also delete the SQL data volume (clean slate)
```

---

## Running without Docker (dev mode)

Useful for hot-reload and debugging. You still need a SQL Server (run just the DB via Docker: `docker compose up -d db`, which exposes it on **localhost:1434**).

**Backend:**
```bash
cd src/ChatBot.API
# Provide config via user-secrets or environment variables (Jwt__Key, AzureOpenAI__*, etc.)
# Point the connection string at localhost:1434 if using the Docker DB.
dotnet run
```

**Frontend:**
```bash
cd frontend
npm install
# Set the API URL the dev server should call:
echo "VITE_API_BASE_URL=http://localhost:5001" > .env.local
npm run dev
```

> `VITE_API_BASE_URL` is baked at **build time**. In Docker it's passed as a build arg; in dev it comes from `.env.local`.

---

## Testing

```bash
dotnet test ChatBot.sln
```

- **Unit tests** (`tests/ChatBot.UnitTests`) — ChatService and DocumentService logic with mocked dependencies.
- **Integration tests** (`tests/ChatBot.IntegrationTests`) — full auth + chat flow via `WebApplicationFactory` against an in-memory EF Core provider (no Azure calls).

---

## API Endpoints

| Method | Route | Auth | Description |
|---|---|---|---|
| `POST` | `/api/auth/register` | — | Create account, returns JWT |
| `POST` | `/api/auth/login` | — | Login, returns JWT |
| `POST` | `/api/documents` | ✅ | Upload a PDF/TXT (multipart `file`) |
| `GET` | `/api/documents` | ✅ | List your documents + indexing status |
| `GET` | `/api/documents/{id}` | ✅ | Get one document |
| `POST` | `/api/chat/stream` | ✅ | Ask a question — SSE streaming response |
| `POST` | `/api/chat` | ✅ | Ask a question — single JSON response |
| `GET` | `/api/chat/conversations` | ✅ | List your conversations |
| `GET` | `/api/chat/conversations/{id}` | ✅ | Get a conversation with messages |
| `GET` | `/health` | — | Liveness + DB connectivity |

> Swagger UI is available at `/swagger` when running in the **Development** environment.

---

## Project Structure

```
ChatBot/
├── src/
│   ├── ChatBot.Domain/          # Entities + interfaces (no external deps)
│   ├── ChatBot.Application/     # DTOs, services (ChatService, DocumentService)
│   ├── ChatBot.Infrastructure/  # EF Core, Azure clients, Identity, PDF parsing
│   └── ChatBot.API/             # Controllers, middleware, DI wiring, Program.cs
├── tests/
│   ├── ChatBot.UnitTests/
│   └── ChatBot.IntegrationTests/
├── frontend/                    # React + Vite + TypeScript chat UI
├── infra/                       # Bicep IaC (main.bicep, params.dev.json)
├── docker-compose.yml
└── .env                         # secrets (gitignored — create this yourself)
```

---

## Troubleshooting

| Symptom | Cause / Fix |
|---|---|
| `docker compose up` fails on a **port conflict** | Another process holds 5174/5001/1434. Stop it, or change the host port mappings in `docker-compose.yml`. |
| Chat returns **"index not found"** | The AI Search index is created on the **first document upload**, not on query. Upload a document first. |
| Document stuck on **Processing** / **Failed** | Check `docker compose logs -f api`. Verify your `.env` Azure credentials and that the deployment names match your Azure OpenAI deployments. |
| **404 from Azure OpenAI** at chat time | The chat/embedding deployment name in `docker-compose.yml` doesn't match Azure. Verify with `az cognitiveservices account deployment list -n <aoai> -g <rg>`. |
| Frontend can't reach the API | `VITE_API_BASE_URL` must point at the API (`http://localhost:5001`). It's baked at build time — rebuild the frontend after changing it. |
