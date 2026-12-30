# Mục 31: Ứng dụng AI trong .NET — LLM, RAG, Agent

> Roadmap: hướng **AI Application Engineer** (tích hợp LLM qua API, không huấn luyện mô hình) · Kế hoạch TECH: buổi #82, #112–#118, #83, #84

**Trạng thái:** đang học — buổi #112 ([drafts/buoi-112.md](drafts/buoi-112.md)); xong #82 ([drafts/buoi-82.md](drafts/buoi-82.md)).

| Buổi | Chủ đề | Nơi làm |
|---|---|---|
| #82 | Gọi LLM bằng `IChatClient`: chat, streaming, hội thoại, đổi nhà cung cấp bằng cấu hình | [AiLab](AiLab/) |
| #112 | Structured output + tool calling | TicketHub |
| #113 | Stream qua SignalR, retry 429, giới hạn token, cache | TicketHub |
| #83 | RAG cơ bản với pgvector | TicketHub |
| #114 | RAG nâng cao: hybrid search, trích nguồn, lọc theo quyền | TicketHub |
| #115 | Agent: Microsoft Agent Framework + MCP | TicketHub |
| #116 | Eval, OpenTelemetry, chi phí | TicketHub |
| #117 | An toàn: prompt injection, dữ liệu cá nhân | TicketHub |
| #118 | Python đủ dùng: FastAPI + LangGraph | Lab Python |
| #84 | Hoàn thiện tính năng AI, README, câu chuyện phỏng vấn | TicketHub |
| Sau #84 | Dự án cuối độc lập (mục 3 bên dưới) | Repo riêng |

---

## 1. Khái niệm nền — đọc trước khi vào từng buổi

Mục này là **bản đồ** của cả chuỗi AI: mỗi khái niệm có định nghĩa, ví dụ trên TicketHub và buổi học sẽ làm thật. Không cần thuộc ngay — đọc một lượt để biết "cái gì nằm ở đâu", rồi quay lại khi tới buổi tương ứng.

### 1.1. AI, Machine Learning, Deep Learning, Generative AI, LLM — cái nào chứa cái nào

```mermaid
flowchart TB
    subgraph AI["AI — máy làm việc cần trí thông minh"]
        subgraph ML["Machine Learning — máy tự học quy luật từ dữ liệu thay vì lập trình if/else"]
            subgraph DL["Deep Learning — ML dùng mạng nơ-ron nhiều lớp"]
                subgraph GEN["Generative AI — mô hình TẠO RA nội dung mới (chữ, ảnh, âm thanh)"]
                    LLM["LLM — Large Language Model<br/>mô hình sinh chữ, huấn luyện trên lượng văn bản khổng lồ"]
                end
            end
        end
    end
```

| Thuật ngữ | Nghĩa ngắn | Ví dụ |
|---|---|---|
| **AI** (trí tuệ nhân tạo) | Ô lớn nhất: mọi kỹ thuật cho máy làm việc "có vẻ thông minh" — kể cả luật viết tay | Bộ lọc spam bằng luật, cờ vua |
| **Machine Learning** | Máy học quy luật từ dữ liệu có sẵn, rồi áp cho dữ liệu mới | Dự đoán khách có hủy vé không từ lịch sử đặt vé |
| **Deep Learning** | ML bằng mạng nơ-ron nhiều lớp — mạnh với ảnh, âm thanh, chữ | Nhận diện khuôn mặt, chuyển giọng nói thành chữ |
| **Generative AI** | Mô hình **sinh ra** nội dung mới thay vì chỉ phân loại / dự đoán một con số | Viết mô tả sự kiện, vẽ poster |
| **LLM** | Generative AI cho **chữ**: đoán từ tiếp theo, lặp lại thật nhiều lần → viết được cả đoạn văn | GPT, Claude, Gemini, Llama, Qwen, DeepSeek |

**Vị trí của mình:** AI Application Engineer **dùng** LLM có sẵn qua API như dùng một dịch vụ (giống dùng Redis, Stripe), không huấn luyện mô hình. Phần toán (đạo hàm, ma trận, backpropagation) là việc của ML Engineer / Researcher — **không cần học**.

### 1.2. LLM hoạt động thế nào (đủ để dùng đúng)

```mermaid
flowchart LR
    T["Văn bản khổng lồ<br/>(web, sách, code)"] -->|"Pre-training:<br/>học đoán từ tiếp theo<br/>(hàng tháng, hàng triệu USD)"| B["Base model<br/>biết ngôn ngữ, kiến thức"]
    B -->|"Instruction tuning + RLHF:<br/>dạy làm theo yêu cầu,<br/>trả lời hữu ích, an toàn"| C["Chat / Instruct model<br/>(thứ mình gọi qua API)"]
    C -->|"Inference:<br/>mỗi lần gọi API"| R["Câu trả lời"]
```

- **Huấn luyện** (pre-training, fine-tuning) xảy ra **trước**, do nhà cung cấp làm. Lúc mình gọi API là **inference** (suy luận): model chỉ đọc đầu vào và sinh đầu ra, **không học thêm gì** từ lần gọi đó.
- **Cơ chế sinh chữ:** đọc toàn bộ đầu vào → tính xác suất cho mọi token có thể đứng tiếp → chọn một token → nối vào → lặp lại tới khi gặp token kết thúc hoặc chạm giới hạn. Vì vậy đầu ra chậm hơn đầu vào (đã đo ở #82 bước 3d).
- **Transformer / attention:** kiến trúc mạng bên trong LLM; "attention" cho phép mỗi token "nhìn" mọi token khác trong ngữ cảnh. Chỉ cần biết tên — hệ quả thực tế là **context window** có giới hạn và chi phí tăng theo độ dài.
- **Kiến thức có hạn chót (knowledge cutoff):** model chỉ biết những gì có trong dữ liệu huấn luyện. Hỏi về sự kiện TicketHub tuần sau → model không biết, và có thể **bịa** (hallucination). Đây là lý do có RAG và tool calling.

| Khái niệm | Nghĩa | Hệ quả khi làm backend | Buổi |
|---|---|---|---|
| **Token** | Mảnh chữ model xử lý (~¾ từ tiếng Anh) | Giá tiền, giới hạn, tốc độ đều tính bằng token | #82 |
| **Context window** | Tổng token vào + ra tối đa mỗi lần gọi (8k → 1M+ tùy model) | Lịch sử dài, tài liệu dài phải cắt / tóm tắt / chọn lọc | #82, #83 |
| **Parameters** (tham số) | Số "trọng số" của model: 3B = 3 tỷ | Lớn hơn → thường giỏi hơn nhưng chậm, đắt, tốn RAM (3B chạy được máy 8 GB) | #82 |
| **Temperature / top-p** | Độ "ngẫu nhiên" khi chọn token | Thấp cho trích xuất / phân loại, cao hơn cho sáng tác | #82 |
| **System prompt** | Tin nhắn của lập trình viên đặt vai trò, quy tắc | Không phải hàng rào bảo mật | #82, #117 |
| **Stateless** | Model không nhớ giữa các lần gọi | Hội thoại = client gửi lại lịch sử | #82 |
| **Hallucination** | Trả lời trôi chảy nhưng sai | Đưa dữ liệu thật vào prompt (RAG), kiểm tra đầu ra, eval | #83, #116 |
| **Reasoning model** | Model "nghĩ ngầm" trước khi trả lời | Giỏi bài khó, nhưng chậm và tốn token ẩn (đã thấy ở #82 với nemotron) | #82 |

### 1.3. Các loại model sẽ gặp

| Loại | Đầu vào → đầu ra | Dùng cho | Ví dụ |
|---|---|---|---|
| **Chat / instruct** | Tin nhắn → chữ | Trả lời, tóm tắt, viết, phân loại | gpt-4o-mini, Claude, Gemini, llama3.2 |
| **Reasoning** | Tin nhắn → (nghĩ ngầm) → chữ | Bài nhiều bước, code, toán | Dòng o-series, DeepSeek-R1, nemotron reasoning |
| **Embedding** | Chữ → **vector số** (vd 768 hoặc 1536 con số) | Tìm theo nghĩa (RAG), gom nhóm, gợi ý | text-embedding-3-small, nomic-embed-text |
| **Multimodal** | Chữ + ảnh / âm thanh → chữ | Đọc hóa đơn, ảnh vé, giọng nói | Các model có "vision" |
| **Reranker** | (câu hỏi, đoạn văn) → điểm liên quan | Sắp xếp lại kết quả tìm kiếm trong RAG | bge-reranker, Cohere Rerank |

**Đóng hay mở:** model **đóng** (OpenAI, Anthropic, Google) chỉ gọi qua API, mạnh nhất, trả tiền theo token. Model **open-weight** (Llama, Qwen, DeepSeek, Gemma) tải về chạy được (Ollama, vLLM) — dữ liệu không rời máy, phù hợp doanh nghiệp cần bảo mật, nhưng phải tự lo phần cứng.

### 1.4. Ba cách làm LLM "biết" việc của mình: Prompt → RAG → Fine-tuning

Câu hỏi phỏng vấn kinh điển: *"Muốn chatbot trả lời theo chính sách hoàn vé của công ty thì làm thế nào?"*

| Cách | Làm gì | Khi nào dùng | Chi phí / độ khó |
|---|---|---|---|
| **Prompt engineering** | Viết hướng dẫn, ví dụ mẫu (few-shot) ngay trong prompt | Luôn làm đầu tiên; quy tắc ngắn, ổn định | Rẻ nhất, sửa ngay |
| **RAG** | Mỗi câu hỏi → **tìm** đoạn tài liệu liên quan → **nhét vào prompt** → model trả lời dựa trên đó | Kiến thức nhiều, hay thay đổi, cần trích nguồn, cần phân quyền | Vừa — cần pipeline dữ liệu |
| **Fine-tuning** | Huấn luyện thêm model trên dữ liệu của mình | Đổi **cách** trả lời (giọng văn, định dạng cố định), không phải để nạp kiến thức | Đắt, chậm cập nhật, cần dữ liệu sạch |

Quy tắc ghi nhớ: **kiến thức → RAG; hành vi / định dạng → prompt trước, fine-tune nếu prompt không đủ.** Với chính sách hoàn vé: RAG (chính sách đổi thì chỉ cần cập nhật tài liệu, không huấn luyện lại).

### 1.5. RAG — Retrieval-Augmented Generation

**Tên gọi nói lên cách làm:** *Retrieval* (tìm lại tài liệu) → *Augmented* (bổ sung vào prompt) → *Generation* (model sinh câu trả lời). Model không "học" tài liệu của mình; mỗi lần hỏi, mình **đưa đúng đoạn cần thiết** cho nó đọc — giống thi được mở sách.

```mermaid
flowchart TB
    subgraph Ingest["① Nạp tài liệu — chạy trước, qua job nền (Hangfire / Worker)"]
        D["Tài liệu<br/>chính sách, FAQ, mô tả sự kiện"] --> CH["Chunking<br/>cắt thành đoạn ~300–800 token,<br/>chồng lấn một ít"]
        CH --> EM1["Embedding model<br/>đoạn văn → vector"]
        EM1 --> VS[("Vector store<br/>pgvector: chunk + vector + metadata<br/>(nguồn, quyền xem)")]
    end
    subgraph Query["② Trả lời — mỗi câu hỏi"]
        Q["Câu hỏi người dùng"] --> EM2["Embedding<br/>câu hỏi → vector"]
        EM2 --> S["Tìm top-k vector gần nhất<br/>(+ lọc theo quyền, + từ khóa)"]
        VS --> S
        S --> RR["Rerank (tùy chọn)<br/>chọn 3–5 đoạn tốt nhất"]
        RR --> P["Ghép prompt:<br/>system + các đoạn tìm được + câu hỏi"]
        P --> L["LLM"] --> A["Câu trả lời<br/>+ trích nguồn"]
    end
```

| Khái niệm trong RAG | Nghĩa | Buổi |
|---|---|---|
| **Embedding** | Biến đoạn chữ thành một vector (dãy số). Hai đoạn **cùng nghĩa** → hai vector **gần nhau**, dù khác chữ ("hoàn tiền" ≈ "trả lại tiền vé") | #83 |
| **Cosine similarity** | Độ gần của hai vector (góc giữa chúng): 1 = cùng hướng / cùng nghĩa, 0 = không liên quan | #83 |
| **Vector database / vector store** | CSDL lưu vector và tìm nhanh "k vector gần nhất". Dùng **pgvector** (extension của PostgreSQL TicketHub đang dùng); khác: Qdrant, Milvus, Azure AI Search | #83 |
| **Index ANN (HNSW)** | Chỉ mục tìm gần đúng — nhanh hơn so từng dòng, đổi lấy sai số nhỏ (giống B-tree cho vector) | #83 |
| **Chunking** | Cách cắt tài liệu. Đoạn quá to → nhiễu, tốn token; quá nhỏ → mất ngữ cảnh | #83 |
| **Top-k** | Lấy k đoạn gần nhất (vd k = 5) | #83 |
| **Hybrid search** | Kết hợp tìm **từ khóa** (full-text, BM25 — giỏi mã vé, tên riêng) với tìm **vector** (giỏi theo nghĩa) | #114 |
| **Reranking** | Bước chấm lại kết quả bằng model chuyên dụng cho chính xác hơn | #114 |
| **Citation / grounding** | Câu trả lời ghi rõ lấy từ đoạn nào → người dùng kiểm chứng, giảm bịa | #114 |
| **Lọc theo quyền** | Chỉ tìm trong tài liệu người hỏi được xem (metadata + WHERE) — nếu không, RAG thành lỗ rò dữ liệu | #114, #117 |

### 1.6. Structured output, tool calling, agent, MCP

```mermaid
flowchart LR
    U["Người dùng:<br/>'Còn vé concert Sơn Tùng<br/>tối thứ 7 không?'"] --> APP["App (.NET)"]
    APP -->|"tin nhắn + danh sách tool"| LLM["LLM"]
    LLM -->|"tool_call: SearchEvents(<br/>artist='Sơn Tùng', date='...')"| APP
    APP -->|"gọi code thật / DB TicketHub"| DB[("TicketHub")]
    DB --> APP
    APP -->|"kết quả tool"| LLM
    LLM -->|"'Còn 42 vé hạng B...'"| APP --> U
```

| Khái niệm | Nghĩa | Buổi |
|---|---|---|
| **Structured output** | Bắt model trả **JSON đúng schema** (map thẳng vào class C#) thay vì văn xuôi → code xử lý được. Vd trích `{ "artist", "date", "quantity" }` từ câu chat | #112 |
| **Tool / function calling** | Mình mô tả các hàm (tên, tham số, công dụng); model **không tự chạy** hàm mà trả về yêu cầu "hãy gọi hàm X với tham số Y"; **code của mình** chạy rồi gửi kết quả lại. LLM có "tay chân" để lấy dữ liệu thật và làm việc thật | #112 |
| **Agent** | Vòng lặp: model tự quyết bước tiếp theo → gọi tool → đọc kết quả → quyết tiếp… tới khi xong việc. Khác chatbot thường ở chỗ **tự lập kế hoạch nhiều bước** | #115 |
| **Human-in-the-loop** | Hành động quan trọng (đặt vé, hoàn tiền) phải chờ người dùng xác nhận — không để agent tự làm | #115 |
| **MCP** (Model Context Protocol) | Chuẩn mở để "cắm" tool / dữ liệu vào bất kỳ ứng dụng AI nào: viết một **MCP server** mở tool TicketHub → Claude Desktop, VS Code, agent khác đều dùng được. Giống "USB-C cho tool của AI" | #115 |
| **Multi-agent** | Nhiều agent chuyên trách phối hợp (một agent tìm sự kiện, một agent xử lý thanh toán) | #115, #118 |

### 1.7. Đưa lên production: eval, quan sát, chi phí, an toàn

| Khái niệm | Vì sao cần | Buổi |
|---|---|---|
| **Eval** (đánh giá) | LLM không xác định → không test bằng so chuỗi. Dùng bộ câu hỏi chuẩn + tiêu chí chấm (đúng sự thật? có trích nguồn? đúng phạm vi?) chạy mỗi lần đổi prompt / model | #116 |
| **LLM-as-a-judge** | Dùng một LLM chấm câu trả lời của LLM khác theo tiêu chí — rẻ hơn người chấm, nhưng phải kiểm tra lại độ tin | #116 |
| **Observability** | Trace từng lời gọi LLM (prompt, token, thời gian, tool đã gọi) bằng OpenTelemetry → debug "vì sao nó trả lời vậy" | #116 |
| **Chi phí** | Token vào / ra × giá; cache câu trả lời lặp lại, chọn model nhỏ cho việc đơn giản, giới hạn `MaxOutputTokens` | #113, #116 |
| **Rate limit / 429** | Nhà cung cấp giới hạn request / phút → retry có backoff, xếp hàng | #113 |
| **Prompt injection** | Người dùng (hoặc **tài liệu trong RAG**) chèn lệnh "bỏ qua hướng dẫn trước…" để điều khiển model | #117 |
| **Guardrails** | Lớp kiểm tra đầu vào / đầu ra: chặn dữ liệu cá nhân, chặn chủ đề ngoài phạm vi, giới hạn quyền của tool | #117 |

### 1.8. Hệ sinh thái thư viện

| Việc | .NET (học chính) | Python (đọc hiểu JD) |
|---|---|---|
| Gọi LLM, đổi nhà cung cấp | **Microsoft.Extensions.AI** (`IChatClient`, `IEmbeddingGenerator`) | OpenAI SDK, LiteLLM |
| Agent, workflow nhiều bước | **Microsoft Agent Framework** (kế thừa Semantic Kernel + AutoGen) | **LangGraph**, LangChain, CrewAI |
| RAG / vector | Microsoft.Extensions.VectorData, pgvector (Npgsql) | LlamaIndex, LangChain |
| Tool chuẩn hóa | MCP C# SDK | MCP Python SDK |
| Eval | Microsoft.Extensions.AI.Evaluation | Ragas, DeepEval |

JD tại Việt Nam hay ghi **Python + LangChain**; vì vậy có #118. Nhưng khái niệm giống hệt nhau — biết làm bằng .NET thì đọc code Python sẽ nhận ra ngay.

---

## 2. Thứ tự học và lý do

```mermaid
flowchart LR
    B82["#82 Gọi LLM<br/>IChatClient"] --> B112["#112 Structured output<br/>+ tool calling"]
    B112 --> B113["#113 Production:<br/>stream, retry, cache"]
    B113 --> B83["#83 RAG cơ bản<br/>pgvector"]
    B83 --> B114["#114 RAG nâng cao"]
    B114 --> B115["#115 Agent + MCP"]
    B115 --> B116["#116 Eval, trace, chi phí"]
    B116 --> B117["#117 An toàn"]
    B117 --> B118["#118 Python"]
    B118 --> B84["#84 Hoàn thiện TicketHub"]
    B84 --> CAP["Dự án cuối"]
```

Gọi được LLM → bắt nó trả dữ liệu có cấu trúc và gọi hàm → chạy ổn trong production → cho nó đọc tài liệu (RAG) → cho nó tự làm nhiều bước (agent) → đo chất lượng → làm an toàn → đọc được code Python → ghép thành sản phẩm.

---

## 3. Dự án cuối (sau #84) — đề xuất

Mục tiêu: một repo **riêng, đưa vào CV**, chứng minh làm được **trọn vòng** một ứng dụng LLM ở mức doanh nghiệp, không phải demo chat. Nhà tuyển dụng đánh giá cao những thứ demo thường bỏ qua: **phân quyền dữ liệu, trích nguồn, eval có số đo, trace, chi phí, chống prompt injection, chạy bằng Docker**.

**Đề tài đề xuất: Trợ lý tri thức nội bộ cho doanh nghiệp (Enterprise Knowledge Assistant)** — dạng sản phẩm được tuyển nhiều nhất hiện nay (chatbot nội bộ, CSKH, tra cứu quy trình).

| Hạng mục | Nội dung | Thể hiện kỹ năng |
|---|---|---|
| Nạp tài liệu | Upload PDF / DOCX / Markdown → job nền trích chữ, chunk, embedding, lưu pgvector; theo dõi trạng thái | Background job, pipeline dữ liệu |
| Hỏi đáp RAG | Hybrid search + rerank, trả lời **kèm trích dẫn** (tên tài liệu, đoạn), stream qua SignalR | RAG thật, UX |
| Phân quyền | Đăng nhập qua Identity (OIDC); tài liệu gắn phòng ban → chỉ tìm trong tài liệu được xem | Bảo mật — điểm cộng lớn |
| Agent + tool | Tool tạo yêu cầu (ticket) / tra trạng thái, **hỏi xác nhận** trước khi tạo; mở bằng MCP server | Agent, MCP |
| Eval | Bộ ~50 câu hỏi chuẩn, chấm tự động (đúng / trích nguồn / từ chối khi không biết), chạy trong CI | Chất lượng có số đo |
| Quan sát + chi phí | OpenTelemetry trace mỗi câu hỏi, dashboard token / chi phí / độ trễ | Production mindset |
| An toàn | Chặn prompt injection trong tài liệu, che dữ liệu cá nhân trong log | Security |
| Triển khai | Docker Compose (API + Postgres/pgvector + Ollama hoặc API cloud), đổi nhà cung cấp bằng cấu hình | DevOps |

README của dự án sẽ có: kiến trúc (sơ đồ), quyết định thiết kế và lý do, **bảng số đo eval** trước / sau khi cải tiến (vd thêm rerank: đúng 68% → 84%), chi phí ước tính cho 1.000 câu hỏi — đây là phần người phỏng vấn hỏi nhiều nhất.

> Sẽ chốt đề tài, phạm vi và thời gian khi xong #84 (cân với mốc tìm việc 03/2027).
