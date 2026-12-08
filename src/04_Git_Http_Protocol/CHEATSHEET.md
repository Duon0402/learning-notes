# Git & HTTP — Sổ tay tra cứu (Mục 04)

> Ôn nhanh: lý thuyết ngắn, cú pháp, ví dụ, sơ đồ. Bài học chi tiết và thực hành: [README.md](README.md).
>
> Lệnh Git chạy được trên Git Bash, PowerShell và CMD (Git 2.23+ cho `switch`/`restore`). HTTP theo RFC 9110.

## Mục lục

**Phần A — Git**
- [1. Mô hình Git](#1-mô-hình-git)
- [2. Lệnh hằng ngày](#2-lệnh-hằng-ngày)
- [3. Branch](#3-branch)
- [4. Merge và rebase](#4-merge-và-rebase)
- [5. Hoàn tác thay đổi](#5-hoàn-tác-thay-đổi)
- [6. Stash và cherry-pick](#6-stash-và-cherry-pick)
- [7. Xử lý conflict](#7-xử-lý-conflict)
- [8. Remote và làm việc nhóm](#8-remote-và-làm-việc-nhóm)
- [9. gitignore và line ending](#9-gitignore-và-line-ending)

**Phần B — HTTP**
- [10. Cấu trúc request và response](#10-cấu-trúc-request-và-response)
- [11. HTTP methods](#11-http-methods)
- [12. Status codes](#12-status-codes)
- [13. Headers và caching](#13-headers-và-caching)
- [14. Cookie, session, token](#14-cookie-session-token)
- [15. CORS](#15-cors)
- [16. HTTPS và TLS](#16-https-và-tls)
- [17. HTTP/1.1, HTTP/2, HTTP/3](#17-http11-http2-http3)
- [18. REST cơ bản](#18-rest-cơ-bản)
- [19. Bẫy hay gặp](#19-bẫy-hay-gặp)
- [20. Câu hỏi phỏng vấn hay gặp](#20-câu-hỏi-phỏng-vấn-hay-gặp)

---

# Phần A — Git

## 1. Mô hình Git

### 1.1 Ba vùng làm việc

Git là hệ quản lý phiên bản **phân tán**: mỗi máy có bản sao đầy đủ lịch sử. File đi qua 3 vùng local rồi mới lên remote.

```mermaid
flowchart LR
    WT["Working tree - file đang sửa"] -->|"git add"| ST["Staging area - index"]
    ST -->|"git commit"| REPO["Local repo - .git"]
    REPO -->|"git push"| RM["Remote - GitHub, GitLab"]
    RM -->|"git fetch"| REPO
    RM -->|"git pull = fetch + merge"| WT
    ST -->|"git restore --staged"| WT
```

| Vùng | Chứa gì | Xem bằng |
|---|---|---|
| Working tree | File trên đĩa, đang sửa | `git status`, `git diff` |
| Staging (index) | Ảnh chụp sẽ vào commit kế tiếp | `git diff --staged` |
| Local repo | Commit đã tạo (thư mục `.git`) | `git log` |
| Remote | Repo trên server | `git log origin/main` |

### 1.2 Object model

| Object | Là gì |
|---|---|
| Blob | Nội dung một file (không chứa tên file) |
| Tree | Một thư mục: danh sách tên → blob / tree con |
| Commit | Snapshot: trỏ tới root tree + author + message + **commit cha** |
| Tag (annotated) | Tên cố định trỏ tới một commit, có message |

- Mỗi object định danh bằng hash SHA-1 của nội dung → đổi bất cứ gì (nội dung, cha, message) là ra hash mới.
- Lịch sử = đồ thị có hướng không chu trình (DAG): commit trỏ về cha. Merge commit có 2 cha.
- **Branch** = file nhỏ chứa hash của 1 commit (con trỏ di động). **HEAD** = con trỏ tới branch hiện tại (hoặc tới commit nếu detached).

```mermaid
flowchart RL
    C3["commit c3"] --> C2["commit c2"] --> C1["commit c1"]
    MAIN["main"] -.-> C3
    HEAD["HEAD"] -.-> MAIN
    C3 --> T["tree"]
    T --> B1["blob Program.cs"]
    T --> B2["blob README.md"]
```

---

## 2. Lệnh hằng ngày

### 2.1 Thiết lập

```bash
git config --global user.name "Ten Cua Ban"
git config --global user.email "ban@example.com"
git config --global init.defaultBranch main
git config --list --show-origin       # xem cấu hình và file chứa nó

git init                              # tạo repo mới trong thư mục hiện tại
git clone <url> [thu-muc]             # sao chép repo từ remote
```

### 2.2 Ghi nhận thay đổi

| Lệnh | Tác dụng |
|---|---|
| `git status` / `git status -s` | Trạng thái file (ngắn gọn với `-s`) |
| `git add <file>` / `git add .` | Đưa thay đổi vào staging |
| `git add -p` | Chọn từng đoạn (hunk) để stage |
| `git commit -m "msg"` | Tạo commit từ staging |
| `git commit -am "msg"` | Stage mọi file **đã được theo dõi** rồi commit (không gồm file mới) |
| `git commit --amend --no-edit` | Gộp thay đổi đang stage vào commit cuối (đổi hash) |
| `git diff` | Working tree so với staging |
| `git diff --staged` | Staging so với commit cuối |
| `git rm <file>` / `git mv a b` | Xóa / đổi tên và stage luôn |

### 2.3 Xem lịch sử

```bash
git log --oneline --graph --all       # đồ thị mọi branch
git log -n 5 --stat                   # 5 commit cuối kèm file thay đổi
git log --author="An" --since="2 weeks ago"
git log -- path/to/file               # lịch sử một file
git show <hash>                       # chi tiết một commit
git blame <file>                      # dòng nào do commit nào sửa
git diff main..feature                # khác biệt giữa 2 branch
```

### 2.4 Commit message — Conventional Commits

**Cú pháp**: `<type>(<scope>): <mô tả ngắn>`

| type | Dùng khi |
|---|---|
| `feat` | Thêm tính năng |
| `fix` | Sửa lỗi |
| `docs` | Chỉ tài liệu |
| `refactor` | Đổi cấu trúc code, không đổi hành vi |
| `test` | Thêm/sửa test |
| `chore` | Việc lặt vặt: build, config, dependency |

Ví dụ: `feat(booking): add seat hold endpoint`, `fix(auth): handle expired refresh token`. Mỗi commit một ý, build được.

---

## 3. Branch

```bash
git branch                       # liệt kê branch local (-a: cả remote)
git branch feature/login         # tạo branch (không chuyển)
git switch feature/login         # chuyển branch
git switch -c feature/login      # tạo + chuyển (cũ: git checkout -b)
git switch -                     # quay về branch trước
git branch -m old new            # đổi tên
git branch -d feature/login      # xóa (chỉ khi đã merge)
git branch -D feature/login      # xóa cưỡng bức
git push origin --delete feature/login   # xóa branch trên remote
```

| Lệnh cũ | Lệnh mới (rõ nghĩa hơn) |
|---|---|
| `git checkout <branch>` | `git switch <branch>` |
| `git checkout -b <branch>` | `git switch -c <branch>` |
| `git checkout -- <file>` | `git restore <file>` |
| `git reset HEAD <file>` | `git restore --staged <file>` |

### 3.1 Detached HEAD

`git checkout <hash>` (hoặc `git switch --detach <hash>`, checkout một tag) → HEAD trỏ thẳng vào commit, không qua branch. Commit tạo ra lúc này không thuộc branch nào → dễ mất khi chuyển đi.

```bash
git switch -c fix/from-old-commit    # giữ lại: tạo branch tại vị trí hiện tại
```
Đã lỡ chuyển đi: tìm hash trong `git reflog` rồi `git branch rescue <hash>`.

### 3.2 Tag

```bash
git tag -a v1.0.0 -m "Release 1.0.0"   # annotated tag (nên dùng cho release)
git tag v1.0.0-rc                      # lightweight tag
git push origin v1.0.0                 # tag không tự đẩy theo push thường
git push origin --tags
```

---

## 4. Merge và rebase

### 4.1 Fast-forward merge

`main` không có commit mới kể từ khi tách branch → Git chỉ **dời con trỏ** `main` tới đầu `feature`, không tạo merge commit.

```bash
git switch main
git merge feature            # fast-forward nếu được
git merge --no-ff feature    # ép tạo merge commit để giữ dấu vết branch
git merge --ff-only feature  # chỉ merge nếu fast-forward được, không thì báo lỗi
```

Trước (main đứng ở B, feature đi tiếp C, D):
```mermaid
gitGraph
    commit id: "A"
    commit id: "B"
    branch feature
    checkout feature
    commit id: "C"
    commit id: "D"
```
Sau `git merge feature`: lịch sử thẳng `A - B - C - D`, `main` và `feature` cùng trỏ vào `D`.

### 4.2 Three-way merge

Hai branch đều có commit mới → Git dùng 3 điểm (đầu `main`, đầu `feature`, tổ tiên chung) để tạo **merge commit** có 2 cha.

```mermaid
gitGraph
    commit id: "A"
    commit id: "B"
    branch feature
    checkout feature
    commit id: "C"
    commit id: "D"
    checkout main
    commit id: "E"
    merge feature id: "M"
```

### 4.3 Rebase

Lấy các commit của `feature` kể từ điểm tách, **phát lại** (replay) lên đầu `main` → lịch sử thẳng. Commit phát lại là commit **mới** (hash mới: C', D').

```bash
git switch feature
git rebase main              # đặt C, D lên trên E
# gặp conflict: sửa file → git add <file> → git rebase --continue
# bỏ cuộc: git rebase --abort
git switch main
git merge feature            # giờ là fast-forward
```

Sau rebase (so với hình 4.2 trước khi merge; C2, D2 là bản phát lại C', D' với hash mới):
```mermaid
gitGraph
    commit id: "A"
    commit id: "B"
    commit id: "E"
    branch feature
    checkout feature
    commit id: "C2"
    commit id: "D2"
```

| | `merge` | `rebase` |
|---|---|---|
| Lịch sử | Giữ nguyên, có merge commit | Thẳng, không có merge commit |
| Hash commit cũ | Giữ nguyên | **Đổi** (viết lại lịch sử) |
| Conflict | Giải một lần | Có thể phải giải ở từng commit |
| An toàn trên branch chung | An toàn | **Không** — quy tắc vàng |
| Dùng khi | Gộp branch vào `main`/`develop` | Cập nhật branch cá nhân theo `main`, dọn commit trước khi mở PR |

**Quy tắc vàng**: không rebase commit **đã push lên branch người khác đang dùng**. Rebase đổi hash → người khác pull về sẽ có lịch sử phân kỳ, commit lặp. Xem [README 4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử).

### 4.4 Interactive rebase

```bash
git rebase -i HEAD~3         # sửa 3 commit gần nhất (mở editor)
```
Trong editor đổi chữ đầu dòng: `pick` (giữ), `reword` (sửa message), `squash`/`fixup` (gộp vào commit trước), `drop` (bỏ), `edit` (dừng để sửa). Chỉ dùng trên commit chưa chia sẻ.

### 4.5 Ba cách merge Pull Request

| Cách | Kết quả trên `main` | Khi nào |
|---|---|---|
| Merge commit | Giữ mọi commit + 1 merge commit | Muốn giữ lịch sử đầy đủ của branch |
| Squash and merge | Gộp cả PR thành **1 commit** | Commit trong PR lộn xộn, muốn `main` gọn |
| Rebase and merge | Các commit được replay lên `main`, không merge commit | Commit trong PR đã sạch, muốn lịch sử thẳng |

---

## 5. Hoàn tác thay đổi

### 5.1 Bảng chọn lệnh

| Tình huống | Lệnh |
|---|---|
| Bỏ thay đổi chưa stage của file | `git restore <file>` |
| Bỏ khỏi staging, giữ thay đổi | `git restore --staged <file>` |
| Sửa message / thêm file vào commit cuối (chưa push) | `git commit --amend` |
| Hủy commit **chưa push** | `git reset [--soft\|--mixed\|--hard] <commit>` |
| Hủy commit **đã push** lên branch chung | `git revert <commit>` |
| Cứu commit đã mất sau reset/rebase | `git reflog` → `git reset --hard <hash>` hoặc `git branch rescue <hash>` |
| Xóa file chưa được theo dõi | `git clean -n` (xem trước) → `git clean -fd` |

### 5.2 reset --soft / --mixed / --hard

`git reset <commit>` dời **branch hiện tại** về `<commit>`; tùy chọn quyết định số phận staging và working tree.

| Tùy chọn | Branch dời về | Staging | Working tree | Dùng khi |
|---|:---:|---|---|---|
| `--soft` | Có | Giữ (thay đổi nằm sẵn trong staging) | Giữ | Gộp vài commit cuối thành 1 |
| `--mixed` (mặc định) | Có | Reset (thay đổi về unstaged) | Giữ | Commit lại theo cách khác |
| `--hard` | Có | Reset | **Mất** thay đổi | Bỏ hẳn, quay lại trạng thái cũ |

```bash
git reset --soft HEAD~2      # bỏ 2 commit cuối, code vẫn ở staging → commit lại 1 lần
git reset --hard origin/main # ép branch local giống hệt remote
```

### 5.3 revert

Tạo commit **mới** đảo ngược thay đổi của commit cũ → không viết lại lịch sử, an toàn với branch đã push.

```bash
git revert a1b2c3d           # đảo ngược 1 commit
git revert -m 1 <merge-hash> # đảo ngược merge commit, giữ phía cha thứ nhất (main)
```

| | `reset` | `revert` |
|---|---|---|
| Cách làm | Dời con trỏ branch về trước | Thêm commit đảo ngược |
| Lịch sử | Bị viết lại | Giữ nguyên |
| Branch đã push | Phải force push — tránh | An toàn |

### 5.4 reflog

Nhật ký **local** mọi lần HEAD di chuyển (commit, reset, rebase, checkout), giữ mặc định khoảng 90 ngày. Là "lưới an toàn" khi lỡ `reset --hard`.

```bash
git reflog
# e4f5a6b HEAD@{0}: reset: moving to HEAD~3
# 9c8d7e6 HEAD@{1}: commit: feat: add booking
git reset --hard HEAD@{1}    # quay lại trước lần reset
```
Reflog không cứu được thay đổi **chưa từng commit** bị `reset --hard` / `restore` xóa.

---

## 6. Stash và cherry-pick

### 6.1 stash

Cất tạm thay đổi chưa commit để chuyển branch, rồi lấy lại sau. Stash là một ngăn xếp (stack).

```bash
git stash                         # cất thay đổi file đã theo dõi (staged + unstaged)
git stash push -u -m "wip login"  # -u: cất cả file untracked
git stash list                    # stash@{0}: On feature: wip login
git stash show -p stash@{0}       # xem nội dung
git stash pop                     # áp dụng stash mới nhất VÀ xóa khỏi list
git stash apply stash@{1}         # áp dụng nhưng GIỮ trong list
git stash drop stash@{0}          # xóa một stash
git stash branch fix/x stash@{0}  # tạo branch mới từ stash
```

| | `pop` | `apply` |
|---|---|---|
| Sau khi áp dụng | Xóa stash | Giữ stash |
| Khi conflict | **Không xóa** stash (giữ để xử lý lại) | Giữ stash |

Mặc định `git stash` **không** cất file untracked (file mới chưa `git add`) và file bị ignore.

### 6.2 cherry-pick

Sao chép **thay đổi** của một commit sang branch hiện tại → tạo commit mới (hash khác). Hay dùng để đưa hotfix từ `main` sang `release`.

```bash
git switch release
git cherry-pick a1b2c3d          # một commit
git cherry-pick -x a1b2c3d       # ghi "(cherry picked from ...)" vào message
git cherry-pick a1b2c3d^..f6e5d4 # một dải commit (gồm cả a1b2c3d)
# conflict: sửa → git add → git cherry-pick --continue / --abort
```

```mermaid
gitGraph
    commit id: "A"
    branch release
    checkout main
    commit id: "B"
    commit id: "fix"
    checkout release
    commit id: "R1"
    cherry-pick id: "fix"
```

---

## 7. Xử lý conflict

Conflict xảy ra khi hai bên sửa **cùng vùng** của cùng file (hoặc một bên sửa, một bên xóa file). Git dừng lại, đánh dấu trong file:

```text
<<<<<<< HEAD
var timeout = 30;        // phía branch hiện tại
=======
var timeout = 60;        // phía branch đang merge vào
>>>>>>> feature/config
```

**Các bước**
```bash
git status                     # xem file "both modified"
# mở file, chọn/ghép nội dung, XÓA hết dòng <<<<<<< ======= >>>>>>>
git add <file>                 # đánh dấu đã giải quyết
git commit                     # merge: hoàn tất merge commit
# rebase: git rebase --continue · cherry-pick: git cherry-pick --continue

git merge --abort              # bỏ merge, quay lại trạng thái trước
git checkout --ours <file>     # lấy nguyên bản phía mình
git checkout --theirs <file>   # lấy nguyên bản phía kia
```
- Khi **rebase**, `ours` là branch đích (`main`) và `theirs` là commit của bạn đang được replay — ngược với merge.
- Sau khi giải: build + chạy test trước khi commit. Giảm conflict: PR nhỏ, pull/rebase theo `main` thường xuyên.

---

## 8. Remote và làm việc nhóm

### 8.1 Lệnh remote

```bash
git remote -v                          # danh sách remote
git remote add origin <url>
git fetch                              # tải commit mới về origin/*, KHÔNG đổi branch local
git fetch --prune                      # xóa origin/* của branch đã bị xóa trên remote
git pull                               # fetch + merge vào branch hiện tại
git pull --rebase                      # fetch + rebase (lịch sử gọn, không merge commit thừa)
git push -u origin feature/login       # đẩy lần đầu + đặt upstream
git push                               # các lần sau
git push --force-with-lease            # force nhưng an toàn hơn
```

| | `fetch` | `pull` |
|---|---|---|
| Tải commit mới | Có | Có |
| Đổi branch local / working tree | Không | Có (merge hoặc rebase) |
| An toàn | Luôn an toàn, xem trước được | Có thể sinh conflict |

| | `--force` | `--force-with-lease` |
|---|---|---|
| Ghi đè remote | Luôn ghi đè | Chỉ ghi đè nếu remote **vẫn ở** vị trí bạn thấy lần fetch cuối |
| Rủi ro | Xóa mất commit người khác vừa push | Bị từ chối nếu có người push xen vào |

### 8.2 Fork, branch protection, workflow

| Khái niệm | Ý nghĩa |
|---|---|
| Branch | Nhánh trong **cùng** repo, cần quyền ghi repo |
| Fork | **Bản sao repo** sang tài khoản của bạn; đóng góp vào repo không có quyền ghi (open source) qua PR |
| Branch protection | Luật cho branch quan trọng (`main`): cấm push thẳng/force push, bắt buộc PR + review + CI xanh |

| Workflow | Mô tả | Hợp với |
|---|---|---|
| Git Flow | `main`, `develop`, `feature/*`, `release/*`, `hotfix/*` | Phát hành theo version định kỳ |
| GitHub Flow | `main` + branch tính năng ngắn → PR → merge → deploy | Web app deploy liên tục |
| Trunk-based | Mọi người merge vào `main` rất thường xuyên (branch sống vài giờ–1 ngày), dùng feature flag | Team có CI/CD mạnh |

```mermaid
flowchart LR
    A["git switch -c feature/x"] --> B["commit nhỏ"] --> C["git push -u origin"] --> D["Mở Pull Request"] --> E["Review + CI"] --> F["Merge vào main"] --> G["Xóa branch"]
```

---

## 9. gitignore và line ending

### 9.1 .gitignore

```gitignore
# .NET
bin/
obj/
*.user
.vs/
# Bí mật, cấu hình local
appsettings.Development.json
.env
# Trừ một file ra khỏi rule
!keep.txt
```

| Mẫu | Khớp |
|---|---|
| `bin/` | Thư mục `bin` ở mọi cấp |
| `/bin/` | Chỉ `bin` ở gốc repo |
| `*.log` | Mọi file `.log` |
| `logs/**/*.txt` | File `.txt` ở mọi cấp trong `logs` |
| `!x` | Phủ định — không ignore `x` |

- Sinh nhanh cho .NET: `dotnet new gitignore`.
- `.gitignore` chỉ có tác dụng với file **chưa được theo dõi**. File đã commit rồi:
```bash
git rm --cached appsettings.Development.json   # bỏ theo dõi, giữ file trên đĩa
git commit -m "chore: stop tracking local settings"
```
- Lỡ commit secret: xóa khỏi file **không đủ** (còn trong lịch sử) → **thu hồi/đổi** secret ngay.
- Kiểm tra vì sao file bị ignore: `git check-ignore -v <file>`.

### 9.2 Line ending

Windows dùng CRLF, Linux/macOS dùng LF → diff "sửa cả file". Chuẩn hóa cho cả team bằng `.gitattributes` commit vào repo (ưu tiên hơn cấu hình từng máy):
```gitattributes
* text=auto
*.sh text eol=lf
*.png binary
```
Cấu hình máy (bổ sung): Windows `git config --global core.autocrlf true`, macOS/Linux `input`.

---

# Phần B — HTTP

## 10. Cấu trúc request và response

HTTP là giao thức **request/response**, **stateless** (mỗi request độc lập; trạng thái giữ bằng cookie/token). Chạy trên TCP (HTTP/1.1, HTTP/2) hoặc QUIC/UDP (HTTP/3).

### 10.1 URL

```text
https://api.example.com:443/v1/orders/42?status=paid&page=2#items
└─┬─┘   └──────┬──────┘ └┬┘ └─────┬────┘ └────────┬────────┘ └─┬─┘
scheme       host      port     path          query        fragment (không gửi lên server)
```

### 10.2 Request

```http
POST /v1/orders HTTP/1.1
Host: api.example.com
Content-Type: application/json
Accept: application/json
Authorization: Bearer <token>
Content-Length: 32

{"productId": 10, "quantity": 2}
```
Gồm: **request line** (method, path, version) → **headers** → dòng trống → **body** (tùy chọn).

### 10.3 Response

```http
HTTP/1.1 201 Created
Content-Type: application/json
Location: /v1/orders/42
Date: Thu, 12 Nov 2026 08:00:00 GMT

{"id": 42, "productId": 10, "quantity": 2, "status": "Pending"}
```
Gồm: **status line** (version, status code, reason) → headers → dòng trống → body.

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Server
    C->>S: TCP handshake + TLS handshake (HTTPS)
    C->>S: POST /v1/orders - headers + JSON body
    S-->>C: 201 Created - Location + JSON body
    C->>S: GET /v1/orders/42 - tái dùng kết nối keep-alive
    S-->>C: 200 OK
```

---

## 11. HTTP methods

### 11.1 Bảng tính chất

- **Safe**: không định thay đổi trạng thái server (chỉ đọc).
- **Idempotent**: gửi 1 lần hay N lần thì **trạng thái server** như nhau (response có thể khác).
- Safe ⇒ idempotent, ngược lại không đúng.

| Method | Dùng để | Safe | Idempotent | Body request | Cacheable |
|---|---|:---:|:---:|:---:|:---:|
| `GET` | Đọc tài nguyên | Có | Có | Không nên | Có |
| `HEAD` | Như GET nhưng chỉ lấy header | Có | Có | Không | Có |
| `OPTIONS` | Hỏi khả năng hỗ trợ (CORS preflight) | Có | Có | Không | Không |
| `POST` | Tạo mới / kích hoạt xử lý | Không | **Không** | Có | Hiếm |
| `PUT` | Tạo hoặc **thay thế toàn bộ** tại URI | Không | Có | Có | Không |
| `PATCH` | Sửa **một phần** | Không | Không đảm bảo | Có | Không |
| `DELETE` | Xóa | Không | Có | Hiếm | Không |

### 11.2 PUT vs PATCH vs POST

| | `POST /orders` | `PUT /orders/42` | `PATCH /orders/42` |
|---|---|---|---|
| Ai quyết định URI | Server (trả về `Location`) | Client | Client |
| Nội dung gửi | Dữ liệu tạo mới | **Toàn bộ** representation | Chỉ phần thay đổi |
| Gửi lặp 2 lần | Có thể tạo 2 đơn | Kết quả như 1 lần | Tùy (`"qty": 5` thì idempotent, "tăng qty 1" thì không) |
| Status thường gặp | `201 Created` | `200 OK` / `204` (hoặc `201` nếu tạo mới) | `200 OK` / `204` |

```http
PATCH /v1/orders/42 HTTP/1.1
Content-Type: application/merge-patch+json

{"quantity": 5}
```
- `DELETE` lần 2 trả `404` vẫn là idempotent — trạng thái cuối giống nhau (không tồn tại). Xem [README 4.B](README.md#b-http-semantics-và-tính-đúng-đắn-của-api).
- Làm `POST` an toàn khi retry: header `Idempotency-Key: <uuid>` — server lưu key, gặp lại thì trả kết quả cũ.

---

## 12. Status codes

| Nhóm | Ý nghĩa |
|---|---|
| `1xx` | Thông tin (`101 Switching Protocols` — nâng lên WebSocket) |
| `2xx` | Thành công |
| `3xx` | Chuyển hướng / dùng cache |
| `4xx` | Lỗi **phía client** — sửa request rồi gửi lại |
| `5xx` | Lỗi **phía server** — client có thể thử lại sau |

| Code | Tên | Dùng khi |
|---|---|---|
| `200` | OK | Thành công, có body |
| `201` | Created | Tạo xong; kèm header `Location` trỏ tới resource mới |
| `202` | Accepted | Đã nhận, xử lý bất đồng bộ sau (job, queue) |
| `204` | No Content | Thành công, không body (thường cho `PUT`/`DELETE`) |
| `301` | Moved Permanently | Chuyển vĩnh viễn (client có thể đổi `POST` thành `GET`) |
| `302` | Found | Chuyển tạm (cũng có thể đổi method) |
| `304` | Not Modified | Cache phía client còn dùng được (`If-None-Match`/`If-Modified-Since`) |
| `307` | Temporary Redirect | Chuyển tạm, **giữ nguyên** method và body |
| `308` | Permanent Redirect | Chuyển vĩnh viễn, **giữ nguyên** method và body |
| `400` | Bad Request | Request sai cú pháp / không đọc được (JSON hỏng, sai kiểu) |
| `401` | Unauthorized | **Chưa xác thực** — thiếu/sai/hết hạn token; kèm `WWW-Authenticate` |
| `403` | Forbidden | **Đã biết là ai** nhưng không có quyền |
| `404` | Not Found | Không có resource (cũng dùng để giấu sự tồn tại) |
| `405` | Method Not Allowed | Resource không hỗ trợ method đó; kèm `Allow` |
| `409` | Conflict | Xung đột trạng thái: trùng email, ghế đã được đặt |
| `412` | Precondition Failed | `If-Match` không khớp — resource đã bị người khác sửa |
| `415` | Unsupported Media Type | `Content-Type` server không nhận |
| `422` | Unprocessable Content | Cú pháp đúng nhưng vi phạm rule nghiệp vụ / validation |
| `429` | Too Many Requests | Vượt rate limit; kèm `Retry-After` |
| `500` | Internal Server Error | Lỗi không lường trước trong server |
| `502` | Bad Gateway | Proxy/gateway nhận phản hồi **không hợp lệ** từ server phía sau |
| `503` | Service Unavailable | Quá tải / bảo trì tạm thời; có thể kèm `Retry-After` |
| `504` | Gateway Timeout | Proxy/gateway **chờ quá lâu** server phía sau |

- `400` vs `422`: JSON hỏng / thiếu field bắt buộc → `400`; JSON đúng nhưng `quantity = -1` → nhiều API dùng `422`, ASP.NET Core mặc định trả `400` cho lỗi validation. Quan trọng là thống nhất trong một API.
- Body lỗi chuẩn: **Problem Details** (`application/problem+json`, RFC 9457) với `type`, `title`, `status`, `detail`, `instance`.

---

## 13. Headers và caching

### 13.1 Header hay dùng

| Header | Hướng | Ý nghĩa / ví dụ |
|---|---|---|
| `Host` | Request | Tên miền đích, bắt buộc từ HTTP/1.1 |
| `Content-Type` | Cả hai | Kiểu dữ liệu **body đang gửi**: `application/json; charset=utf-8` |
| `Accept` | Request | Kiểu dữ liệu client **muốn nhận**: `application/json` |
| `Content-Length` | Cả hai | Số byte body |
| `Authorization` | Request | `Bearer <jwt>`, `Basic <base64>` |
| `User-Agent` | Request | Phần mềm client |
| `Location` | Response | URI resource mới (201) hoặc đích chuyển hướng (3xx) |
| `Cache-Control` | Cả hai | Chính sách cache |
| `ETag` | Response | "Phiên bản" của resource: `"v5"` |
| `If-None-Match` / `If-Match` | Request | Điều kiện theo ETag |
| `Set-Cookie` / `Cookie` | Response / Request | Gửi và trả cookie |
| `Retry-After` | Response | Bao lâu nữa thử lại (429, 503) |
| `X-Correlation-Id` | Cả hai | Header tự đặt để truy vết request qua nhiều service |

Content negotiation: client gửi `Accept`, server chọn định dạng và báo bằng `Content-Type`; không đáp ứng được → `406 Not Acceptable`.

### 13.2 Cache-Control

| Giá trị | Ý nghĩa |
|---|---|
| `max-age=3600` | Dùng bản cache 3600 giây không cần hỏi lại |
| `no-cache` | **Được lưu** nhưng phải hỏi lại server (revalidate) trước mỗi lần dùng |
| `no-store` | **Không được lưu** ở đâu cả (dữ liệu nhạy cảm) |
| `private` | Chỉ trình duyệt được lưu, proxy/CDN không |
| `public` | Proxy/CDN cũng được lưu |

### 13.3 ETag — conditional request

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Server
    C->>S: GET /products/10
    S-->>C: 200 OK, ETag v5, body
    C->>S: GET /products/10, If-None-Match v5
    S-->>C: 304 Not Modified, không body
    C->>S: PUT /products/10, If-Match v5
    S-->>C: 412 Precondition Failed nếu đã lên v6
```
- `If-None-Match` + `GET` → tiết kiệm băng thông (304).
- `If-Match` + `PUT`/`PATCH` → optimistic concurrency, chống lost update (412).

---

## 14. Cookie, session, token

Cookie: server gửi `Set-Cookie`, trình duyệt **tự động** gửi lại trong header `Cookie` cho các request tới cùng domain.

```http
Set-Cookie: sid=abc123; Path=/; Max-Age=3600; HttpOnly; Secure; SameSite=Lax
```

| Thuộc tính | Tác dụng |
|---|---|
| `HttpOnly` | JavaScript không đọc được (`document.cookie`) → giảm hại khi bị XSS |
| `Secure` | Chỉ gửi qua HTTPS |
| `SameSite=Strict` | Không gửi trong request xuất phát từ site khác |
| `SameSite=Lax` | Gửi khi điều hướng top-level bằng GET từ site khác; mặc định của Chrome khi không ghi |
| `SameSite=None` | Luôn gửi cross-site, **bắt buộc** kèm `Secure` |
| `Max-Age` / `Expires` | Thời hạn; không có → session cookie (mất khi đóng trình duyệt) |
| `Domain`, `Path` | Phạm vi gửi |

| | Session (cookie) | Token (JWT Bearer) |
|---|---|---|
| Trạng thái lưu ở | Server (session store) | Trong token, server không cần lưu |
| Gửi bằng | Trình duyệt tự gửi cookie | Client tự gắn `Authorization: Bearer` |
| Thu hồi | Dễ (xóa session) | Khó trước khi hết hạn → token ngắn hạn + refresh token |
| Rủi ro chính | CSRF (vì tự gửi) → SameSite, anti-forgery token | Lộ token (XSS nếu lưu `localStorage`) |
| Hợp với | Web app server-render, cùng domain | SPA, mobile, API giữa các service |

---

## 15. CORS

**Same-origin policy**: JavaScript trên trình duyệt chỉ đọc được response từ **cùng origin** (scheme + host + port). CORS là cơ chế để server **nới** chính sách này, cho phép origin khác đọc response.

| URL trang | URL API | Cùng origin? |
|---|---|---|
| `https://app.com` | `https://app.com/api` | Có |
| `https://app.com` | `http://app.com` | Không (khác scheme) |
| `https://app.com` | `https://api.app.com` | Không (khác host) |
| `http://localhost:5173` | `http://localhost:5000` | Không (khác port) |

### 15.1 Simple request vs preflight

- **Simple**: `GET`/`HEAD`/`POST`, chỉ header cơ bản, `Content-Type` là `text/plain`, `multipart/form-data` hoặc `application/x-www-form-urlencoded` → gửi thẳng, trình duyệt kiểm tra `Access-Control-Allow-Origin` ở response.
- **Preflight**: mọi trường hợp còn lại (`PUT`, `DELETE`, `Content-Type: application/json`, header `Authorization`…) → trình duyệt gửi `OPTIONS` hỏi trước.

```mermaid
sequenceDiagram
    participant B as Browser - app.com
    participant A as API - api.com
    B->>A: OPTIONS /orders, Origin app.com, Access-Control-Request-Method PUT, Access-Control-Request-Headers content-type, authorization
    A-->>B: 204, Access-Control-Allow-Origin app.com, Allow-Methods PUT, Allow-Headers content-type, authorization, Max-Age 600
    B->>A: PUT /orders/42 kèm Origin app.com
    A-->>B: 200 OK, Access-Control-Allow-Origin app.com
    Note over B: Thiếu header cho phép thì JS không đọc được response
```

| Response header | Ý nghĩa |
|---|---|
| `Access-Control-Allow-Origin` | Origin được phép (`https://app.com` hoặc `*`) |
| `Access-Control-Allow-Methods` | Method được phép |
| `Access-Control-Allow-Headers` | Header request được phép |
| `Access-Control-Allow-Credentials: true` | Cho gửi cookie; khi đó Allow-Origin **không được** là `*` |
| `Access-Control-Max-Age` | Cache kết quả preflight (giây) |

- CORS **không bảo vệ API**: chỉ trình duyệt thực thi; Postman, curl, server khác gọi thoải mái. Request vẫn tới server — trình duyệt chỉ chặn JS **đọc** response. Bảo vệ API bằng authentication/authorization.
- Lỗi CORS chỉ thấy trong console trình duyệt; sửa ở **server** (khai báo origin), không sửa ở client.

---

## 16. HTTPS và TLS

HTTPS = HTTP chạy bên trong kết nối **TLS**. Cổng mặc định 443.

| HTTPS bảo vệ | HTTPS không bảo vệ |
|---|---|
| **Bí mật**: nội dung, URL path, query, header, cookie bị mã hóa | Tên miền đích (DNS, SNI) và IP vẫn lộ |
| **Toàn vẹn**: không sửa được dữ liệu trên đường | Server bị hack, lỗ hổng ứng dụng (SQL injection, XSS) |
| **Xác thực server**: đúng là `bank.com` nhờ certificate | Dữ liệu sau khi tới server / log |

### 16.1 TLS 1.3 handshake (1-RTT)

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Server
    C->>S: TCP SYN, SYN-ACK, ACK
    C->>S: ClientHello - phiên bản, cipher suites, key share
    S-->>C: ServerHello - cipher chọn, key share
    S-->>C: Certificate + CertificateVerify + Finished - đã mã hóa
    Note over C: Kiểm tra certificate - chuỗi tới Root CA, hostname, hạn
    C->>S: Finished
    C->>S: HTTP request - mã hóa bằng session key đối xứng
    S-->>C: HTTP response
```
- Trao đổi khóa (ECDHE) → hai bên tự tính ra cùng **session key** mà không gửi nó qua mạng; dữ liệu sau đó mã hóa **đối xứng** (AES-GCM, ChaCha20) vì nhanh.
- Mật mã **bất đối xứng** dùng để xác thực: server ký bằng private key, client kiểm tra bằng public key trong certificate.
- TLS 1.2 cần 2 round-trip; TLS 1.3 cần 1 (và có 0-RTT khi nối lại).

### 16.2 Certificate và HSTS

- Certificate chứa public key + tên miền + hạn, được **CA** ký. Client tin vì chuỗi certificate dẫn tới Root CA trong trust store của OS/trình duyệt.
- Self-signed: không ai bảo chứng → trình duyệt cảnh báo; chỉ dùng dev (`dotnet dev-certs https --trust`).
- HSTS: `Strict-Transport-Security: max-age=31536000; includeSubDomains` → trình duyệt tự dùng HTTPS cho domain trong thời gian đó, chống tấn công hạ cấp xuống HTTP.

---

## 17. HTTP/1.1, HTTP/2, HTTP/3

| | HTTP/1.1 | HTTP/2 | HTTP/3 |
|---|---|---|---|
| Năm | 1997 | 2015 | 2022 |
| Tầng vận chuyển | TCP | TCP | **QUIC trên UDP** |
| Định dạng | Text | Binary frames | Binary frames |
| Nhiều request song song | Mỗi kết nối 1 request tại một thời điểm → trình duyệt mở ~6 kết nối | **Multiplexing** nhiều stream trên 1 kết nối | Multiplexing, stream độc lập |
| Head-of-line blocking | Ở tầng HTTP | Hết ở tầng HTTP, **còn ở TCP** (mất 1 gói chặn mọi stream) | Hết (QUIC xử lý mất gói theo từng stream) |
| Nén header | Không | HPACK | QPACK |
| TLS | Tùy chọn | Thực tế bắt buộc với trình duyệt | Tích hợp sẵn TLS 1.3 |
| Thiết lập kết nối | TCP + TLS | TCP + TLS | 1-RTT, 0-RTT khi nối lại; giữ kết nối khi đổi mạng (Wi-Fi → 4G) |

gRPC chạy trên HTTP/2. Kestrel (ASP.NET Core) hỗ trợ cả ba.

---

## 18. REST cơ bản

REST = phong cách thiết kế API xoay quanh **resource** (danh từ) định danh bằng URI, thao tác bằng HTTP method chuẩn, stateless.

### 18.1 Ánh xạ CRUD

| Thao tác | Method + URI | Thành công | Lỗi hay gặp |
|---|---|---|---|
| Danh sách | `GET /orders?status=paid&page=2&pageSize=20` | `200` | `400` |
| Chi tiết | `GET /orders/42` | `200` | `404` |
| Tạo | `POST /orders` | `201` + `Location` | `400`, `409`, `422` |
| Thay thế | `PUT /orders/42` | `200` / `204` | `404`, `412` |
| Sửa một phần | `PATCH /orders/42` | `200` / `204` | `404`, `422` |
| Xóa | `DELETE /orders/42` | `204` | `404` |
| Resource con | `GET /customers/7/orders` | `200` | `404` |
| Hành động ngoài CRUD | `POST /orders/42/cancel` | `200` / `202` | `409` |

### 18.2 Quy ước đặt tên

| Nên | Không nên |
|---|---|
| `GET /orders` | `GET /getOrders` (động từ trong URI) |
| `/orders/42` (danh từ số nhiều) | `/order/42`, `/Orders/42` |
| `/order-items` (kebab-case, chữ thường) | `/orderItems`, `/order_items` |
| Lọc/sắp/trang ở query: `?sort=-createdAt&page=1` | Nhét điều kiện lọc vào path |
| Version: `/v1/orders` hoặc header | Đổi contract mà không đổi version |

### 18.3 Gọi thử bằng curl

```bash
curl -i https://jsonplaceholder.typicode.com/posts/1          # -i: in cả header

curl -i -X POST https://jsonplaceholder.typicode.com/posts \
  -H "Content-Type: application/json" \
  -d '{"title":"hello","body":"world","userId":1}'            # 201 Created

curl -i -X DELETE https://jsonplaceholder.typicode.com/posts/1 # 200 OK
curl -v https://example.com                                    # -v: xem cả TLS handshake
```
PowerShell: dùng `curl.exe` (vì `curl` có thể là alias của `Invoke-WebRequest`) hoặc `Invoke-RestMethod`. Collection Postman của bài: [`postman/public-api-collection.json`](postman/public-api-collection.json).

---

## 19. Bẫy hay gặp

**Git**
- **Rebase branch đã chia sẻ** — người khác bị lịch sử phân kỳ → chỉ rebase branch cá nhân; branch chung dùng merge/revert ([README 4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử)).
- **`git push --force` lên branch chung** — xóa commit người khác → `--force-with-lease`, và bật branch protection cho `main`.
- **`reset --hard` commit đã push** — phải force push, phá lịch sử chung → dùng `git revert`.
- **Tưởng `reset --hard` là mất hẳn** — commit vẫn còn trong `git reflog`; chỉ thay đổi chưa commit là mất thật.
- **`git stash` không cất file mới** — file untracked vẫn nằm lại khi chuyển branch → `git stash -u`.
- **`stash pop` bị conflict** — stash **không** bị xóa; giải conflict, `git add`, rồi `git stash drop` thủ công ([README 4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử)).
- **Thêm vào `.gitignore` nhưng file vẫn bị theo dõi** — `.gitignore` không áp dụng cho file đã track → `git rm --cached <file>`.
- **Commit secret rồi xóa ở commit sau** — vẫn nằm trong lịch sử → thu hồi secret ngay.
- **Commit trên detached HEAD rồi chuyển branch** — commit "mất" → `git switch -c <branch>` trước khi rời đi, hoặc tìm lại trong reflog.
- **Quên ours/theirs đảo ngược khi rebase** — `--ours` lúc rebase là `main`, không phải code của bạn.
- **Diff đỏ cả file do CRLF/LF** — commit `.gitattributes` với `* text=auto`.
- **`git pull` tạo merge commit thừa** — `git pull --rebase` (hoặc `git config --global pull.rebase true`) cho branch cá nhân.

**HTTP**
- **Dùng `GET` để sửa/xóa dữ liệu** — crawler, prefetch, cache có thể gọi lại → `GET` phải safe.
- **Nhầm `PUT` và `PATCH`** — `PUT` thay thế toàn bộ, field thiếu có thể bị xóa/về mặc định tùy contract ([README 4.B](README.md#b-http-semantics-và-tính-đúng-đắn-của-api)).
- **Nghĩ `DELETE` lần 2 trả 404 là không idempotent** — idempotent xét trạng thái server, không xét response.
- **Retry `POST` khi timeout** — tạo trùng đơn → `Idempotency-Key`.
- **Nhầm 401 và 403** — 401 = chưa biết bạn là ai, 403 = biết nhưng không cho.
- **Trả `200` kèm `{"success": false}`** — client/monitoring không nhận ra lỗi → dùng đúng status code + Problem Details.
- **Trả `500` cho lỗi validation** — lỗi client phải là 4xx.
- **Hiểu `no-cache` là "không cache"** — `no-cache` vẫn lưu nhưng phải revalidate; không lưu là `no-store`.
- **Tưởng CORS là bảo mật API** — chỉ trình duyệt tuân theo; vẫn phải có authentication/authorization.
- **`Access-Control-Allow-Origin: *` kèm credentials** — trình duyệt từ chối → khai báo origin cụ thể.
- **Sửa lỗi CORS ở frontend** — cấu hình phải ở server (hoặc dùng proxy dev).
- **Cookie đăng nhập thiếu `HttpOnly`/`Secure`/`SameSite`** — dễ bị XSS đánh cắp, gửi qua HTTP, CSRF.
- **Redirect `POST` bằng 301/302** — client có thể đổi thành `GET`, mất body → dùng `307`/`308`.
- **Tin HTTPS là "an toàn tuyệt đối"** — chỉ bảo vệ đường truyền, không bảo vệ lỗ hổng ứng dụng.

---

## 20. Câu hỏi phỏng vấn hay gặp

**Câu 1: `git merge` và `git rebase` khác nhau thế nào? Khi nào không được rebase?**
- Merge: giữ nguyên lịch sử, tạo merge commit (trừ khi fast-forward). Hash commit cũ không đổi.
- Rebase: phát lại commit của branch lên đầu branch đích → lịch sử thẳng, commit phát lại có hash mới.
- Quy tắc vàng: không rebase commit đã push lên branch người khác đang dùng (họ pull về sẽ bị lịch sử phân kỳ, commit lặp). Rebase để cập nhật branch cá nhân theo `main`, merge để gộp vào branch chung. → xem [mục 4](#4-merge-và-rebase)

**Câu 2: `git reset` và `git revert` khác nhau thế nào? Commit lỗi đã push lên `main` thì làm gì?**
- `reset`: dời con trỏ branch về commit cũ → viết lại lịch sử, branch đã push phải force push.
- `revert`: tạo commit mới đảo ngược thay đổi → giữ lịch sử, an toàn với branch chung.
- Đã push lên `main` → `git revert <hash>` (merge commit: `git revert -m 1 <hash>`). → xem [mục 5](#5-hoàn-tác-thay-đổi)

**Câu 3: `reset --soft`, `--mixed`, `--hard` khác nhau thế nào?**
- Cả ba đều dời branch về commit chỉ định.
- `--soft`: giữ thay đổi trong staging → hay dùng để gộp vài commit cuối thành 1.
- `--mixed` (mặc định): thay đổi về unstaged, working tree giữ nguyên.
- `--hard`: mất thay đổi ở staging và working tree. → xem [mục 5](#5-hoàn-tác-thay-đổi)

**Câu 4: Lỡ `git reset --hard` mất mấy commit. Cứu được không?**
- Được, nếu đã commit: `git reflog` ghi mọi lần HEAD di chuyển (mặc định ~90 ngày, chỉ local) → tìm hash rồi `git reset --hard <hash>` hoặc `git branch rescue <hash>`.
- Không cứu được thay đổi chưa từng commit. → xem [mục 5](#5-hoàn-tác-thay-đổi)

**Câu 5: `git fetch` và `git pull` khác nhau thế nào?**
- `fetch`: tải commit mới về `origin/*`, không đổi branch local → luôn an toàn, xem trước được.
- `pull` = `fetch` + `merge` (hoặc `rebase` với `--rebase`) vào branch hiện tại → có thể sinh conflict.
- Branch cá nhân nên `git pull --rebase` để tránh merge commit thừa. → xem [mục 8](#8-remote-và-làm-việc-nhóm)

**Câu 6: Cần force push thì nên dùng gì?**
- `--force` luôn ghi đè remote → có thể xóa commit người khác vừa push.
- `--force-with-lease` chỉ ghi đè nếu remote vẫn ở vị trí bạn thấy lần fetch cuối, nếu có người push xen vào thì bị từ chối.
- Branch chung (`main`) nên bật branch protection: cấm push thẳng/force push, bắt buộc PR + review + CI. → xem [mục 8](#8-remote-và-làm-việc-nhóm)

**Câu 7: Gặp conflict khi merge thì xử lý thế nào? Làm sao giảm conflict?**
- `git status` xem file "both modified" → sửa file, xóa hết dấu `<<<<<<<` `=======` `>>>>>>>` → `git add` → `git commit` (rebase: `git rebase --continue`). Bỏ cuộc: `git merge --abort`.
- Build + chạy test trước khi commit.
- Giảm conflict: PR nhỏ, cập nhật theo `main` thường xuyên.
- Bẫy: khi rebase, `--ours` là `main`, `--theirs` là commit của bạn (ngược với merge). → xem [mục 7](#7-xử-lý-conflict)

**Câu 8: Đang code dở thì phải sửa gấp bug ở branch khác. Làm gì? Đưa hotfix từ `main` sang `release` thế nào?**
- `git stash push -u -m "wip"` (cất cả file untracked) → chuyển branch sửa bug → quay lại `git stash pop`.
- Hotfix: `git switch release` → `git cherry-pick <hash>` → tạo commit mới (hash khác) với cùng thay đổi.
- Bẫy: `stash pop` bị conflict thì stash không bị xóa, phải `git stash drop` thủ công sau khi giải. → xem [mục 6](#6-stash-và-cherry-pick)

**Câu 9: Safe và idempotent là gì? `PUT`, `PATCH`, `POST` khác nhau thế nào?**
- Safe: không thay đổi trạng thái server (`GET`, `HEAD`, `OPTIONS`). Idempotent: gửi 1 lần hay N lần, trạng thái server như nhau (`GET`, `PUT`, `DELETE`).
- `POST`: tạo mới, server quyết định URI, không idempotent. `PUT`: thay thế toàn bộ tại URI, idempotent. `PATCH`: sửa một phần, không đảm bảo idempotent.
- `DELETE` lần 2 trả 404 vẫn idempotent vì xét trạng thái server, không xét response. → xem [mục 11](#11-http-methods)

**Câu 10: Client gọi `POST /orders` bị timeout rồi retry, kết quả tạo 2 đơn. Xử lý thế nào?**
- `POST` không idempotent nên retry có thể tạo trùng.
- Client gửi header `Idempotency-Key: <uuid>`; server lưu key, gặp lại key đó thì trả kết quả cũ thay vì tạo mới. → xem [mục 11](#11-http-methods)

**Câu 11: 401 và 403 khác nhau thế nào? Khi nào dùng 400, 409, 422?**
- 401: chưa xác thực (thiếu/sai/hết hạn token). 403: đã biết là ai nhưng không có quyền.
- 400: request sai cú pháp (JSON hỏng, sai kiểu). 422: cú pháp đúng nhưng vi phạm validation/rule (ASP.NET Core mặc định trả 400 cho lỗi validation). 409: xung đột trạng thái (trùng email, ghế đã được đặt).
- Lỗi client là 4xx, không trả 500 hay `200` kèm `{"success": false}`. Body lỗi dùng Problem Details. → xem [mục 12](#12-status-codes)

**Câu 12: `Cache-Control: no-cache` và `no-store` khác nhau thế nào? ETag dùng để làm gì?**
- `no-cache`: được lưu nhưng phải hỏi lại server trước mỗi lần dùng. `no-store`: không được lưu ở đâu cả (dữ liệu nhạy cảm).
- ETag là "phiên bản" của resource. `GET` + `If-None-Match` → `304 Not Modified` nếu chưa đổi (tiết kiệm băng thông).
- `PUT`/`PATCH` + `If-Match` → `412 Precondition Failed` nếu đã bị người khác sửa (optimistic concurrency). → xem [mục 13](#13-headers-và-caching)

**Câu 13: Session cookie và JWT khác nhau thế nào? Cookie đăng nhập cần những thuộc tính gì?**
- Session: trạng thái lưu ở server, trình duyệt tự gửi cookie, thu hồi dễ; rủi ro CSRF.
- JWT: trạng thái nằm trong token, server không cần lưu, client tự gắn `Authorization: Bearer`; khó thu hồi trước khi hết hạn → token ngắn hạn + refresh token.
- Cookie: `HttpOnly` (JS không đọc được, giảm hại XSS), `Secure` (chỉ HTTPS), `SameSite` (chống CSRF). → xem [mục 14](#14-cookie-session-token)

**Câu 14: CORS là gì? Frontend báo lỗi CORS thì sửa ở đâu? CORS có bảo vệ API không?**
- Same-origin policy: JS trên trình duyệt chỉ đọc được response cùng origin (scheme + host + port). CORS là cơ chế để server nới chính sách này.
- Request không "simple" (`PUT`, `DELETE`, `Content-Type: application/json`, header `Authorization`) → trình duyệt gửi preflight `OPTIONS` trước.
- Sửa ở server (khai báo origin được phép). Cho gửi cookie thì `Allow-Origin` không được là `*`.
- Không bảo vệ API: chỉ trình duyệt thực thi, Postman/curl gọi thoải mái → vẫn cần authentication/authorization. → xem [mục 15](#15-cors)

**Câu 15: HTTPS hoạt động thế nào? HTTP/2 và HTTP/3 cải thiện gì so với HTTP/1.1?**
- TLS handshake: server gửi certificate (client kiểm tra chuỗi tới Root CA, hostname, hạn); hai bên trao đổi khóa (ECDHE) tự tính ra session key; dữ liệu sau đó mã hóa đối xứng vì nhanh.
- HTTPS bảo vệ đường truyền (bí mật, toàn vẹn, xác thực server), không bảo vệ lỗ hổng ứng dụng.
- HTTP/2: binary, multiplexing nhiều stream trên 1 kết nối, nén header; còn head-of-line blocking ở TCP. HTTP/3: chạy trên QUIC/UDP, hết head-of-line blocking, kết nối nhanh hơn. → xem [mục 16](#16-https-và-tls), [mục 17](#17-http11-http2-http3)
