# Git và HTTP — Sổ tay tra cứu (Mục 04)

> **Dùng khi:** cần tra lệnh Git (branch, merge / rebase, hoàn tác, stash, remote), xử lý conflict; tra method / status code / header HTTP, CORS, HTTPS; ôn phỏng vấn.
> **Phiên bản:** Git 2.23+ (cho `switch` / `restore`); lệnh chạy trên Git Bash, PowerShell, CMD. HTTP theo RFC 9110.
> **Bài học đầy đủ:** [README.md](README.md) · **Code:** Postman collection [`postman/public-api-collection.json`](postman/public-api-collection.json) (JSONPlaceholder).

## Mục lục

- [0. Tra nhanh](#0-tra-nhanh)
- **Khái niệm — Git**
  - [1. Mô hình Git: ba vùng, object, DAG](#1-mô-hình-git-ba-vùng-object-dag)
  - [2. Branch, HEAD, tag](#2-branch-head-tag)
  - [3. Merge và rebase](#3-merge-và-rebase)
  - [4. Hoàn tác: restore, reset, revert, reflog](#4-hoàn-tác-restore-reset-revert-reflog)
  - [5. Stash và cherry-pick](#5-stash-và-cherry-pick)
  - [6. Xử lý conflict](#6-xử-lý-conflict)
  - [7. Remote và làm việc nhóm](#7-remote-và-làm-việc-nhóm)
- **Khái niệm — HTTP**
  - [8. Request, response, URL](#8-request-response-url)
  - [9. HTTP methods: safe, idempotent](#9-http-methods-safe-idempotent)
  - [10. Status codes](#10-status-codes)
  - [11. Headers và caching](#11-headers-và-caching)
  - [12. Cookie, session, token](#12-cookie-session-token)
  - [13. CORS](#13-cors)
  - [14. HTTPS và TLS](#14-https-và-tls)
  - [15. HTTP/1.1, HTTP/2, HTTP/3](#15-http11-http2-http3)
  - [16. REST cơ bản](#16-rest-cơ-bản)
- **Thực hành**
  - [17. Lệnh Git hằng ngày và Conventional Commits](#17-lệnh-git-hằng-ngày-và-conventional-commits)
  - [18. gitignore và line ending](#18-gitignore-và-line-ending)
  - [19. Kịch bản Git của bài](#19-kịch-bản-git-của-bài)
  - [20. Gọi API bằng Postman và curl](#20-gọi-api-bằng-postman-và-curl)
- **Tra cứu**
  - [21. So sánh nhanh: chọn cái nào](#21-so-sánh-nhanh-chọn-cái-nào)
  - [22. Bẫy hay gặp](#22-bẫy-hay-gặp)
  - [23. Câu hỏi phỏng vấn](#23-câu-hỏi-phỏng-vấn)
  - [24. Nguồn](#24-nguồn)

---

## 0. Tra nhanh

| Cần làm gì | Lệnh / cú pháp | Xem |
|---|---|---|
| Tạo và chuyển branch | `git switch -c feature/x` | [2](#2-branch-head-tag) |
| Cập nhật branch cá nhân theo `main` | `git rebase main` (hoặc `git pull --rebase`) | [3](#3-merge-và-rebase) |
| Gộp branch, giữ dấu vết | `git merge --no-ff feature/x` | [3](#3-merge-và-rebase) |
| Dọn vài commit cuối trước khi mở PR | `git rebase -i HEAD~3` / `git reset --soft HEAD~3` | [3](#3-merge-và-rebase) |
| Bỏ khỏi staging, giữ thay đổi | `git restore --staged <file>` | [4](#4-hoàn-tác-restore-reset-revert-reflog) |
| Hủy commit đã push lên branch chung | `git revert <hash>` | [4](#4-hoàn-tác-restore-reset-revert-reflog) |
| Cứu commit sau `reset --hard` | `git reflog` → `git branch rescue <hash>` | [4](#4-hoàn-tác-restore-reset-revert-reflog) |
| Cất tạm việc dở, kể cả file mới | `git stash push -u -m "wip"` → `git stash pop` | [5](#5-stash-và-cherry-pick) |
| Đưa hotfix sang branch khác | `git cherry-pick -x <hash>` | [5](#5-stash-và-cherry-pick) |
| Bỏ dở merge đang conflict | `git merge --abort` | [6](#6-xử-lý-conflict) |
| Force push an toàn | `git push --force-with-lease` | [7](#7-remote-và-làm-việc-nhóm) |
| Ngừng theo dõi file đã commit | `git rm --cached <file>` + `.gitignore` | [18](#18-gitignore-và-line-ending) |
| Chọn method cho cập nhật | `PUT` thay toàn bộ, `PATCH` sửa một phần | [9](#9-http-methods-safe-idempotent) |
| Retry `POST` không tạo trùng | Header `Idempotency-Key: <uuid>` | [9](#9-http-methods-safe-idempotent) |
| Chọn status code lỗi | `400` cú pháp, `401` chưa xác thực, `403` không quyền, `409` xung đột, `422` validation | [10](#10-status-codes) |
| Cache có kiểm tra lại / không lưu | `Cache-Control: no-cache` / `no-store` | [11](#11-headers-và-caching) |
| Chống lost update | `ETag` + `If-Match` → `412` | [11](#11-headers-và-caching) |
| Frontend báo lỗi CORS | Khai báo origin ở **server** (`Access-Control-Allow-Origin`) | [13](#13-cors) |
| Xem header và TLS khi gọi API | `curl -i` / `curl -v` | [20](#20-gọi-api-bằng-postman-và-curl) |

---

## 1. Mô hình Git: ba vùng, object, DAG

**Là gì** — Git là hệ quản lý phiên bản **phân tán**: mỗi máy có bản sao đầy đủ lịch sử. File đi qua 3 vùng local rồi mới lên remote.

**Sơ đồ: ba vùng**

```mermaid
flowchart LR
    WT["Working tree - file đang sửa"] -->|"git add"| ST["Staging area - index"]
    ST -->|"git commit"| REPO["Local repo - .git"]
    REPO -->|"git push"| RM["Remote - GitHub, GitLab"]
    RM -->|"git fetch"| REPO
    RM -->|"git pull = fetch + tích hợp"| WT
    ST -->|"git restore --staged"| WT
```

| Vùng | Chứa gì | Xem bằng |
|---|---|---|
| Working tree | File trên đĩa, đang sửa | `git status`, `git diff` |
| Staging (index) | Ảnh chụp sẽ vào commit kế tiếp | `git diff --staged` |
| Local repo | Commit đã tạo (thư mục `.git`) | `git log` |
| Remote | Repo trên server | `git log origin/main` |

**Object model**

| Object | Là gì |
|---|---|
| Blob | Nội dung một file (không chứa tên file) |
| Tree | Một thư mục: danh sách tên → blob / tree con |
| Commit | Snapshot: trỏ tới root tree + author + message + **commit cha** |
| Tag (annotated) | Tên cố định trỏ tới một commit, có message |

```mermaid
flowchart RL
    C3["commit c3"] --> C2["commit c2"] --> C1["commit c1"]
    MAIN["main"] -.-> C3
    HEAD["HEAD"] -.-> MAIN
    C3 --> T["tree"]
    T --> B1["blob Program.cs"]
    T --> B2["blob README.md"]
```

**Lưu ý**
- Mỗi object định danh bằng hash của nội dung (mặc định SHA-1) → đổi bất cứ gì (nội dung, cha, message) là ra hash mới.
- Lịch sử = đồ thị có hướng không chu trình (**DAG**): commit trỏ về cha; merge commit có 2 cha.
- **Branch** = con trỏ nhẹ chứa hash của 1 commit. **HEAD** = con trỏ tới branch hiện tại (hoặc thẳng tới commit nếu detached).

→ README [2.A](README.md#a-bản-chất-kiến-trúc-git-đồ-thị-dag--cơ-chế-dịch-chuyển-con-trỏ)

## 2. Branch, HEAD, tag

**Cú pháp**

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

**Detached HEAD** — `git checkout <hash>` (hoặc `git switch --detach <hash>`, checkout một tag) → HEAD trỏ thẳng vào commit, không qua branch. Commit tạo lúc này không thuộc branch nào → dễ mất khi chuyển đi.

```bash
git switch -c fix/from-old-commit    # giữ lại: tạo branch tại vị trí hiện tại
```

**Tag**

```bash
git tag -a v1.0.0 -m "Release 1.0.0"   # annotated tag (nên dùng cho release)
git tag v1.0.0-rc                      # lightweight tag
git push origin v1.0.0                 # tag không tự đẩy theo push thường
git push origin --tags
```

**Lưu ý** — Lỡ rời detached HEAD: tìm hash trong `git reflog` rồi `git branch rescue <hash>`.

## 3. Merge và rebase

**Là gì**
- **Fast-forward merge**: branch đích không có commit mới kể từ khi tách → Git chỉ **dời con trỏ**, không tạo merge commit.
- **3-way merge**: hai branch đều có commit mới → dùng 3 điểm (đầu branch hiện tại, đầu branch được merge, **tổ tiên chung gần nhất**) để tạo **merge commit** có 2 cha. Giữ lịch sử phân nhánh thật, đồ thị phức tạp hơn.
- **Rebase**: lấy các commit của branch tính năng kể từ điểm tách, **phát lại** (replay) lên đầu branch đích → lịch sử thẳng; commit phát lại có **hash mới** (viết lại lịch sử).

**Cú pháp**

```bash
git switch main
git merge feature            # fast-forward nếu được
git merge --no-ff feature    # ép tạo merge commit để giữ dấu vết branch
git merge --ff-only feature  # chỉ merge nếu fast-forward được, không thì báo lỗi

git switch feature
git rebase main              # đặt commit của feature lên trên main
# gặp conflict: sửa file → git add <file> → git rebase --continue
# bỏ cuộc: git rebase --abort
git switch main
git merge feature            # giờ là fast-forward
```

**Sơ đồ** — fast-forward: trước merge, `main` đứng ở B, `feature` đi tiếp C, D; sau `git merge feature` lịch sử thẳng `A - B - C - D`, `main` và `feature` cùng trỏ `D`.

```mermaid
gitGraph
    commit id: "A"
    commit id: "B"
    branch feature
    checkout feature
    commit id: "C"
    commit id: "D"
```

3-way merge (main có thêm E):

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

Sau `git rebase main` (C2, D2 là bản phát lại C', D' với hash mới):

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
| Dùng khi | Gộp branch vào `main` / `develop` | Cập nhật branch cá nhân theo `main`, dọn commit trước khi mở PR |

**Interactive rebase**

```bash
git rebase -i HEAD~3         # sửa 3 commit gần nhất (mở editor)
```

Trong editor đổi chữ đầu dòng: `pick` (giữ), `reword` (sửa message), `squash` / `fixup` (gộp vào commit trước), `drop` (bỏ), `edit` (dừng để sửa).

**Ba cách merge Pull Request**

| Cách | Kết quả trên `main` | Khi nào |
|---|---|---|
| Merge commit | Giữ mọi commit + 1 merge commit | Muốn giữ lịch sử đầy đủ của branch |
| Squash and merge | Gộp cả PR thành **1 commit** | Commit trong PR lộn xộn, muốn `main` gọn |
| Rebase and merge | Commit được replay lên `main`, không merge commit | Commit trong PR đã sạch, muốn lịch sử thẳng |

**Lưu ý**
- **Quy tắc vàng**: không rebase commit **đã push lên branch người khác đang dùng** — đổi hash → người khác pull về bị lịch sử phân kỳ, commit lặp.
- `--no-ff` giữ ranh giới tính năng trên đồ thị và cho phép revert cả tính năng bằng một lệnh `git revert -m 1 <merge-hash>`.

→ README [2.A](README.md#a-bản-chất-kiến-trúc-git-đồ-thị-dag--cơ-chế-dịch-chuyển-con-trỏ), [4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử), [5.A](README.md#a-git-branching--history)

## 4. Hoàn tác: restore, reset, revert, reflog

**Bảng chọn lệnh**

| Tình huống | Lệnh |
|---|---|
| Bỏ thay đổi chưa stage của file | `git restore <file>` |
| Bỏ khỏi staging, giữ thay đổi | `git restore --staged <file>` |
| Sửa message / thêm file vào commit cuối (chưa push) | `git commit --amend` |
| Hủy commit **chưa push** | `git reset [--soft\|--mixed\|--hard] <commit>` |
| Hủy commit **đã push** lên branch chung | `git revert <commit>` |
| Cứu commit đã mất sau reset / rebase | `git reflog` → `git reset --hard <hash>` hoặc `git branch rescue <hash>` |
| Xóa file chưa được theo dõi | `git clean -n` (xem trước) → `git clean -fd` |

**reset --soft / --mixed / --hard** — `git reset <commit>` dời **branch hiện tại** về `<commit>`; tùy chọn quyết định số phận staging và working tree.

| Tùy chọn | Branch dời về | Staging | Working tree | Dùng khi |
|---|:---:|---|---|---|
| `--soft` | Có | Giữ (thay đổi nằm sẵn trong staging) | Giữ | Gộp vài commit cuối thành 1 |
| `--mixed` (mặc định) | Có | Reset (thay đổi về unstaged) | Giữ | Commit lại theo cách khác |
| `--hard` | Có | Reset | **Mất** thay đổi | Bỏ hẳn, quay lại trạng thái cũ |

```bash
git reset --soft HEAD~2      # bỏ 2 commit cuối, code vẫn ở staging → commit lại 1 lần
git reset --hard origin/main # ép branch local giống hệt remote
```

**revert** — tạo commit **mới** đảo ngược thay đổi của commit cũ → không viết lại lịch sử, an toàn với branch đã push.

```bash
git revert a1b2c3d           # đảo ngược 1 commit
git revert -m 1 <merge-hash> # đảo ngược merge commit, giữ phía cha thứ nhất (main)
```

| | `reset` | `revert` |
|---|---|---|
| Cách làm | Dời con trỏ branch về trước | Thêm commit đảo ngược |
| Lịch sử | Bị viết lại | Giữ nguyên |
| Branch đã push | Phải force push — tránh | An toàn |

**reflog** — nhật ký **local** mọi lần HEAD di chuyển (commit, reset, rebase, checkout). Mặc định giữ **90 ngày** (`gc.reflogExpire`); entry không còn reachable giữ **30 ngày** (`gc.reflogExpireUnreachable`). Là "lưới an toàn" khi lỡ `reset --hard`.

```bash
git reflog
# e4f5a6b HEAD@{0}: reset: moving to HEAD~3
# 9c8d7e6 HEAD@{1}: commit: feat: add booking
git reset --hard HEAD@{1}    # quay lại trước lần reset
```

**Lưu ý** — Reflog không cứu được thay đổi **chưa từng commit** bị `reset --hard` / `restore` xóa.

## 5. Stash và cherry-pick

**Là gì**
- **stash**: cất tạm thay đổi chưa commit (working tree + staging) vào `refs/stash` để làm sạch working tree, chuyển branch, rồi lấy lại sau. Stash là một **ngăn xếp** (stack): `stash@{0}` mới nhất.
- **cherry-pick**: sao chép **thay đổi** của một commit sang branch hiện tại → tạo commit mới (hash khác). Hay dùng để đưa hotfix từ `main` sang `release`.

**Cú pháp: stash**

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

**Cú pháp: cherry-pick**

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

**Lưu ý**
- Mặc định `git stash` **không** cất file untracked (file mới chưa `git add`) và file bị ignore → cần `-u` (hoặc `-a` cho cả file ignore).
- `stash pop` bị conflict: giải conflict, `git add`, kiểm tra `git stash list` rồi `git stash drop` thủ công.

→ README [2.A](README.md#a-bản-chất-kiến-trúc-git-đồ-thị-dag--cơ-chế-dịch-chuyển-con-trỏ), [4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử)

## 6. Xử lý conflict

**Là gì** — conflict xảy ra khi hai bên sửa **cùng vùng** của cùng file (hoặc một bên sửa, một bên xóa file). Git dừng lại, đánh dấu trong file:

```text
<<<<<<< HEAD
var timeout = 30;        // phía branch hiện tại
=======
var timeout = 60;        // phía branch đang merge vào
>>>>>>> feature/config
```

**Cú pháp**

```bash
git status                     # xem file "both modified"
# mở file, chọn / ghép nội dung, XÓA hết dòng <<<<<<< ======= >>>>>>>
git add <file>                 # đánh dấu đã giải quyết
git commit                     # merge: hoàn tất merge commit
# rebase: git rebase --continue · cherry-pick: git cherry-pick --continue

git merge --abort              # bỏ merge, quay lại trạng thái trước
git checkout --ours <file>     # lấy nguyên bản phía mình
git checkout --theirs <file>   # lấy nguyên bản phía kia
```

**Lưu ý**
- Khi **rebase**, `ours` là branch đích (`main`) và `theirs` là commit của bạn đang được replay — ngược với merge.
- Sau khi giải: build + chạy test trước khi commit. Giảm conflict: PR nhỏ, pull / rebase theo `main` thường xuyên.

## 7. Remote và làm việc nhóm

**Cú pháp**

```bash
git remote -v                          # danh sách remote
git remote add origin <url>
git fetch                              # tải commit mới về origin/*, KHÔNG đổi branch local
git fetch --prune                      # xóa origin/* của branch đã bị xóa trên remote
git pull                               # fetch + tích hợp vào branch hiện tại
git pull --rebase                      # fetch + rebase (lịch sử gọn, không merge commit thừa)
git push -u origin feature/login       # đẩy lần đầu + đặt upstream
git push                               # các lần sau
git push --force-with-lease            # force nhưng an toàn hơn
```

| | `fetch` | `pull` |
|---|---|---|
| Tải commit mới | Có | Có |
| Đổi branch local / working tree | Không | Có (fast-forward, merge hoặc rebase) |
| An toàn | Luôn an toàn, xem trước được | Có thể sinh conflict |

| | `--force` | `--force-with-lease` |
|---|---|---|
| Ghi đè remote | Luôn ghi đè | Chỉ ghi đè nếu remote **vẫn ở** vị trí bạn thấy lần fetch cuối |
| Rủi ro | Xóa mất commit người khác vừa push | Bị từ chối nếu có người push xen vào |

**Fork, branch protection, workflow**

| Khái niệm | Ý nghĩa |
|---|---|
| Branch | Nhánh trong **cùng** repo, cần quyền ghi repo |
| Fork | **Bản sao repo** sang tài khoản của bạn; đóng góp vào repo không có quyền ghi (open source) qua PR |
| Branch protection | Luật cho branch quan trọng (`main`): cấm push thẳng / force push, bắt buộc PR + review + CI xanh |

| Workflow | Mô tả | Hợp với |
|---|---|---|
| Git Flow | `main`, `develop`, `feature/*`, `release/*`, `hotfix/*` | Phát hành theo version định kỳ |
| GitHub Flow | `main` + branch tính năng ngắn → PR → merge → deploy | Web app deploy liên tục |
| Trunk-based | Mọi người merge vào `main` rất thường xuyên (branch sống vài giờ – 1 ngày), dùng feature flag | Team có CI/CD mạnh |

```mermaid
flowchart LR
    A["git switch -c feature/x"] --> B["commit nhỏ"] --> C["git push -u origin"] --> D["Mở Pull Request"] --> E["Review + CI"] --> F["Merge vào main"] --> G["Xóa branch"]
```

**Lưu ý** — Theo tài liệu `git pull` hiện tại, khi không cấu hình gì thì `pull` mặc định chỉ **fast-forward** (`--ff-only`): branch local đã phân kỳ với remote thì lệnh dừng, phải chọn `--rebase` / `--no-rebase` hoặc đặt `pull.rebase` / `pull.ff`. Branch cá nhân: `git config --global pull.rebase true`.

---

## 8. Request, response, URL

**Là gì** — HTTP là giao thức **request / response**, **stateless**: mỗi request độc lập về mặt giao thức, server không tự nhớ trạng thái client giữa các request (trạng thái giữ bằng cookie / session / token). Chạy trên TCP (HTTP/1.1, HTTP/2) hoặc QUIC / UDP (HTTP/3).

**URL**

```text
https://api.example.com:443/v1/orders/42?status=paid&page=2#items
└─┬─┘   └──────┬──────┘ └┬┘ └─────┬────┘ └────────┬────────┘ └─┬─┘
scheme       host      port     path          query        fragment (không gửi lên server)
```

**Request** — **request line** (method, path, version) → **headers** → dòng trống → **body** (tùy chọn).

```http
POST /v1/orders HTTP/1.1
Host: api.example.com
Content-Type: application/json
Accept: application/json
Authorization: Bearer <token>
Content-Length: 32

{"productId": 10, "quantity": 2}
```

**Response** — **status line** (version, status code, reason) → headers → dòng trống → body.

```http
HTTP/1.1 201 Created
Content-Type: application/json
Location: /v1/orders/42
Date: Thu, 12 Nov 2026 08:00:00 GMT

{"id": 42, "productId": 10, "quantity": 2, "status": "Pending"}
```

**Sơ đồ**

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

→ README [2.B](README.md#b-giao-thức-httphttps--web-semantics)

## 9. HTTP methods: safe, idempotent

**Là gì**
- **Safe**: request không được thiết kế để thay đổi trạng thái server (chỉ đọc).
- **Idempotent**: gửi 1 lần hay N lần thì **hiệu ứng lên trạng thái server** như nhau (response có thể khác).
- Safe ⇒ idempotent; ngược lại không đúng.

| Method | Dùng để | Safe | Idempotent | Body request | Cacheable |
|---|---|:---:|:---:|:---:|:---:|
| `GET` | Đọc tài nguyên | Có | Có | Không nên | Có |
| `HEAD` | Như GET nhưng chỉ lấy header | Có | Có | Không | Có |
| `OPTIONS` | Hỏi khả năng hỗ trợ (CORS preflight) | Có | Có | Không | Không |
| `POST` | Tạo mới / kích hoạt xử lý | Không | **Không** | Có | Hiếm |
| `PUT` | Tạo hoặc **thay thế toàn bộ** tại URI | Không | Có | Có | Không |
| `PATCH` | Sửa **một phần** | Không | Không đảm bảo | Có | Không |
| `DELETE` | Xóa | Không | Có | Hiếm | Không |

**PUT, PATCH, POST**

| | `POST /orders` | `PUT /orders/42` | `PATCH /orders/42` |
|---|---|---|---|
| Ai quyết định URI | Server (trả về `Location`) | Client | Client |
| Nội dung gửi | Dữ liệu tạo mới | **Toàn bộ** representation | Chỉ phần thay đổi (format tùy API: JSON Merge Patch, JSON Patch…) |
| Gửi lặp 2 lần | Có thể tạo 2 đơn | Kết quả như 1 lần | Tùy (`"qty": 5` thì idempotent, "tăng qty 1" thì không) |
| Status thường gặp | `201 Created` | `200 OK` / `204` (hoặc `201` nếu tạo mới) | `200 OK` / `204` |

```http
PATCH /v1/orders/42 HTTP/1.1
Content-Type: application/merge-patch+json

{"quantity": 5}
```

**Lưu ý**
- `DELETE` lần 2 trả `404` vẫn là idempotent — trạng thái cuối giống nhau (không tồn tại).
- `PUT` với field thiếu thì xử lý ra sao là **contract** của endpoint; đừng mặc định field thiếu về `null` / `0` khi chưa xem contract.
- Làm `POST` an toàn khi retry: header `Idempotency-Key: <uuid>` — server lưu key, gặp lại thì trả kết quả cũ. Idempotency thực tế còn phụ thuộc implementation và side effect.

→ README [2.B](README.md#b-giao-thức-httphttps--web-semantics), [4.B](README.md#b-http-semantics-và-tính-đúng-đắn-của-api), [5.B](README.md#b-http-methods--idempotency)

## 10. Status codes

**Là gì**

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
| `204` | No Content | Thành công, không body (thường cho `PUT` / `DELETE`) |
| `301` | Moved Permanently | Chuyển vĩnh viễn (client có thể đổi `POST` thành `GET`) |
| `302` | Found | Chuyển tạm (cũng có thể đổi method) |
| `304` | Not Modified | Cache phía client còn dùng được (`If-None-Match` / `If-Modified-Since`) |
| `307` | Temporary Redirect | Chuyển tạm, **giữ nguyên** method và body |
| `308` | Permanent Redirect | Chuyển vĩnh viễn, **giữ nguyên** method và body |
| `400` | Bad Request | Request sai cú pháp / không đọc được (JSON hỏng, sai kiểu) |
| `401` | Unauthorized | **Chưa xác thực** — thiếu / sai / hết hạn token; kèm `WWW-Authenticate` |
| `403` | Forbidden | **Đã biết là ai** nhưng không có quyền |
| `404` | Not Found | Không có resource (cũng dùng để giấu sự tồn tại) |
| `405` | Method Not Allowed | Resource không hỗ trợ method đó; kèm `Allow` |
| `406` | Not Acceptable | Không có định dạng khớp `Accept` |
| `409` | Conflict | Xung đột trạng thái: trùng email, ghế đã được đặt |
| `412` | Precondition Failed | `If-Match` không khớp — resource đã bị người khác sửa |
| `415` | Unsupported Media Type | `Content-Type` server không nhận |
| `422` | Unprocessable Content | Cú pháp đúng nhưng vi phạm rule nghiệp vụ / validation |
| `429` | Too Many Requests | Vượt rate limit; kèm `Retry-After` |
| `500` | Internal Server Error | Lỗi không lường trước trong server |
| `502` | Bad Gateway | Proxy / gateway nhận phản hồi **không hợp lệ** từ server phía sau |
| `503` | Service Unavailable | Quá tải / bảo trì tạm thời; có thể kèm `Retry-After` |
| `504` | Gateway Timeout | Proxy / gateway **chờ quá lâu** server phía sau |

**Lưu ý**
- `400` vs `422`: JSON hỏng / thiếu field bắt buộc → `400`; JSON đúng nhưng `quantity = -1` → nhiều API dùng `422`, ASP.NET Core (`[ApiController]`) mặc định trả `400` cho lỗi validation. Quan trọng là thống nhất trong một API.
- Body lỗi chuẩn: **Problem Details** (`application/problem+json`, RFC 9457) với `type`, `title`, `status`, `detail`, `instance`.

→ README [2.B](README.md#b-giao-thức-httphttps--web-semantics)

## 11. Headers và caching

**Header hay dùng**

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
| `Access-Control-Allow-Origin` | Response | Origin được phép đọc response qua CORS (mục 13) |
| `Retry-After` | Response | Bao lâu nữa thử lại (429, 503) |
| `X-Correlation-Id` | Cả hai | Header tự đặt để truy vết request qua nhiều service |

**Content negotiation** — client gửi `Accept`, server chọn định dạng và báo bằng `Content-Type`; không đáp ứng được → `406 Not Acceptable`.

**Cache-Control**

| Giá trị | Ý nghĩa |
|---|---|
| `max-age=3600` | Dùng bản cache 3600 giây không cần hỏi lại |
| `no-cache` | **Được lưu** nhưng phải hỏi lại server (revalidate) trước mỗi lần dùng |
| `no-store` | **Không được lưu** ở đâu cả (dữ liệu nhạy cảm) |
| `private` | Chỉ trình duyệt được lưu, proxy / CDN không |
| `public` | Proxy / CDN cũng được lưu |

**Sơ đồ: ETag và conditional request**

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

**Lưu ý**
- `If-None-Match` + `GET` → tiết kiệm băng thông (304).
- `If-Match` + `PUT` / `PATCH` → optimistic concurrency, chống lost update (412).

→ README [2.B](README.md#b-giao-thức-httphttps--web-semantics)

## 12. Cookie, session, token

**Là gì** — cookie: server gửi `Set-Cookie`, trình duyệt **tự động** gửi lại trong header `Cookie` cho các request tới cùng domain.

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

## 13. CORS

**Là gì** — **Same-origin policy**: JavaScript trên trình duyệt chỉ đọc được response từ **cùng origin** (scheme + host + port). **CORS** là cơ chế để server **nới** chính sách này bằng response header (`Access-Control-Allow-Origin`…).

| URL trang | URL API | Cùng origin? |
|---|---|---|
| `https://app.com` | `https://app.com/api` | Có |
| `https://app.com` | `http://app.com` | Không (khác scheme) |
| `https://app.com` | `https://api.app.com` | Không (khác host) |
| `http://localhost:5173` | `http://localhost:5000` | Không (khác port) |

**Simple request và preflight**
- **Simple**: `GET` / `HEAD` / `POST`, chỉ header cơ bản, `Content-Type` là `text/plain`, `multipart/form-data` hoặc `application/x-www-form-urlencoded` → gửi thẳng, trình duyệt kiểm tra `Access-Control-Allow-Origin` ở response.
- **Preflight**: mọi trường hợp còn lại (`PUT`, `DELETE`, `Content-Type: application/json`, header `Authorization`…) → trình duyệt gửi `OPTIONS` hỏi trước.

**Sơ đồ**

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

**Lưu ý**
- CORS **không bảo vệ API**: chỉ trình duyệt thực thi; Postman, curl, server khác gọi thoải mái. Request vẫn tới server — trình duyệt chỉ chặn JS **đọc** response. Bảo vệ API bằng authentication / authorization.
- Lỗi CORS chỉ thấy trong console trình duyệt; sửa ở **server** (khai báo origin), không sửa ở client.

→ README [2.B](README.md#b-giao-thức-httphttps--web-semantics)

## 14. HTTPS và TLS

**Là gì** — HTTPS = HTTP chạy bên trong kết nối **TLS**. Cổng mặc định 443.

| HTTPS bảo vệ | HTTPS không bảo vệ |
|---|---|
| **Bí mật**: nội dung, URL path, query, header, cookie bị mã hóa | Tên miền đích (DNS, SNI) và IP vẫn lộ |
| **Toàn vẹn**: không sửa được dữ liệu trên đường | Server bị hack, lỗ hổng ứng dụng (SQL injection, XSS) |
| **Xác thực server**: đúng là `bank.com` nhờ certificate | Dữ liệu sau khi tới server / log |

**Sơ đồ: TLS 1.3 handshake (1-RTT)**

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

**Certificate và HSTS**
- Certificate chứa public key + tên miền + hạn, được **CA** ký. Client tin vì chuỗi certificate dẫn tới Root CA trong **trust store** của OS / trình duyệt, và phải qua kiểm tra hostname, hạn.
- Self-signed: không ai bảo chứng → client cảnh báo hoặc từ chối (nguy cơ MITM); chỉ dùng dev (`dotnet dev-certs https --trust`).
- HSTS: `Strict-Transport-Security: max-age=31536000; includeSubDomains` → trình duyệt tự dùng HTTPS cho domain trong thời gian đó, chống tấn công hạ cấp xuống HTTP.

→ README [2.B](README.md#b-giao-thức-httphttps--web-semantics), [5.C](README.md#c-https-tls--certificate)

## 15. HTTP/1.1, HTTP/2, HTTP/3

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

**Lưu ý** — gRPC chạy trên HTTP/2. Kestrel (ASP.NET Core) hỗ trợ cả ba.

## 16. REST cơ bản

**Là gì** — REST = phong cách thiết kế API xoay quanh **resource** (danh từ) định danh bằng URI, thao tác bằng HTTP method chuẩn, stateless.

**Ánh xạ CRUD**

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

**Quy ước đặt tên**

| Nên | Không nên |
|---|---|
| `GET /orders` | `GET /getOrders` (động từ trong URI) |
| `/orders/42` (danh từ số nhiều) | `/order/42`, `/Orders/42` |
| `/order-items` (kebab-case, chữ thường) | `/orderItems`, `/order_items` |
| Lọc / sắp / trang ở query: `?sort=-createdAt&page=1` | Nhét điều kiện lọc vào path |
| Version: `/v1/orders` hoặc header | Đổi contract mà không đổi version |

---

## 17. Lệnh Git hằng ngày và Conventional Commits

**Thiết lập**

```bash
git config --global user.name "Ten Cua Ban"
git config --global user.email "ban@example.com"
git config --global init.defaultBranch main
git config --list --show-origin       # xem cấu hình và file chứa nó

git init                              # tạo repo mới trong thư mục hiện tại
git clone <url> [thu-muc]             # sao chép repo từ remote
```

**Ghi nhận thay đổi**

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

**Xem lịch sử**

```bash
git log --oneline --graph --all       # đồ thị mọi branch
git log -n 5 --stat                   # 5 commit cuối kèm file thay đổi
git log --author="An" --since="2 weeks ago"
git log -- path/to/file               # lịch sử một file
git show <hash>                       # chi tiết một commit
git blame <file>                      # dòng nào do commit nào sửa
git diff main..feature                # khác biệt giữa 2 branch
git bisect start; git bisect bad; git bisect good <hash>   # tìm commit gây lỗi bằng chia đôi
```

**Conventional Commits** — `<type>(<scope>): <mô tả ngắn>`

| type | Dùng khi |
|---|---|
| `feat` | Thêm tính năng |
| `fix` | Sửa lỗi |
| `docs` | Chỉ tài liệu |
| `refactor` | Đổi cấu trúc code, không đổi hành vi |
| `test` | Thêm / sửa test |
| `chore` | Việc lặt vặt: build, config, dependency |

Ví dụ: `feat(booking): add seat hold endpoint`, `fix(auth): handle expired refresh token`. Mỗi commit một ý, build được.

## 18. gitignore và line ending

**.gitignore**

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

- Lỡ commit secret: xóa khỏi file **không đủ** (còn trong lịch sử) → **thu hồi / đổi** secret ngay.
- Kiểm tra vì sao file bị ignore: `git check-ignore -v <file>`.

**Line ending** — Windows dùng CRLF, Linux / macOS dùng LF → diff "sửa cả file". Chuẩn hóa cho cả team bằng `.gitattributes` commit vào repo (ưu tiên hơn cấu hình từng máy):

```gitattributes
* text=auto
*.sh text eol=lf
*.png binary
```

Cấu hình máy (bổ sung): Windows `git config --global core.autocrlf true`, macOS / Linux `input`.

## 19. Kịch bản Git của bài

**Kịch bản 1: chuỗi 5 commit sạch** (CMD, thư mục `learning-notes`)

```cmd
dotnet new gitignore
git add .gitignore
git commit -m "chore: add .gitignore for dotnet solution"
git add README.md
git commit -m "docs: add root readme outlining roadmap progress"
git add src/01_CSharp_Basics
git commit -m "feat(basics): implement 5 foundational csharp concepts and notes"
git add src/02_Linq_Async
git commit -m "feat(linq-async): add linq deferred execution and async await deep dive"
git add src/03_DotnetCli_MultiProject
git commit -m "feat(cli-multiproject): organize 3-project solution architecture with tests"
git log --oneline -n 5
```

**Kịch bản 2: branch, stash, rebase, fast-forward**

```cmd
git switch -c feature/http-demo
echo Dang viet do dang... >> temp.txt
git stash push -u -m "Luu tam cong viec dang lam tren branch feature"
git stash pop
del temp.txt
git add src/04_Git_Http_Protocol/
git commit -m "feat(http): document git internals and http specifications"
git switch main
git pull origin main
git switch feature/http-demo
git rebase main
git switch main
git merge feature/http-demo        # fast-forward vì feature đã nằm trên main
git branch -d feature/http-demo
```

**Lưu ý** — `temp.txt` là file **mới** (untracked): `git stash push` không có `-u` sẽ không cất nó (Git báo không có gì để lưu nếu không còn thay đổi nào khác). Bản trên thêm `-u`; README dùng lệnh không có `-u`.

→ README [3.A](README.md#a-kịch-bản-1-xây-dựng-chuỗi-5-commit-sạch-bằng-git-cli), [3.B](README.md#b-kịch-bản-2-thực-hành-git-nâng-cao-branch-stash-merge-rebase)

## 20. Gọi API bằng Postman và curl

**Kịch bản 3: JSONPlaceholder** (API giả lập, không ghi dữ liệu bền vững). Collection: [`postman/public-api-collection.json`](postman/public-api-collection.json).

| Request | Kết quả theo README | Điểm cần thấy |
|---|---|---|
| `GET https://jsonplaceholder.typicode.com/posts` | `200 OK` | Header `Content-Type: application/json; charset=utf-8` |
| `POST .../posts`, `Content-Type: application/json`, body `{"title", "body", "userId": 1}` | `201 Created`, response mô phỏng có `id: 101` | Server chọn id, không lưu thật |
| `DELETE .../posts/1` | `200 OK` hoặc `204 No Content` tùy dịch vụ | Idempotent dù response có thể khác |

**curl**

```bash
curl -i https://jsonplaceholder.typicode.com/posts/1          # -i: in cả header

curl -i -X POST https://jsonplaceholder.typicode.com/posts \
  -H "Content-Type: application/json" \
  -d '{"title":"hello","body":"world","userId":1}'            # 201 Created

curl -i -X DELETE https://jsonplaceholder.typicode.com/posts/1
curl -v https://example.com                                    # -v: xem cả TLS handshake
```

**Lưu ý** — PowerShell: dùng `curl.exe` (vì `curl` có thể là alias của `Invoke-WebRequest`) hoặc `Invoke-RestMethod`.

→ README [3.C](README.md#c-kịch-bản-3-thực-hành-gọi-public-api-bằng-postman--kiểm-chứng-http), [Phụ lục](README.md#phụ-lục-postman-collection)

---

## 21. So sánh nhanh: chọn cái nào

| Cặp | Khác biệt cốt lõi |
|---|---|
| `merge` vs `rebase` | Giữ lịch sử + merge commit vs lịch sử thẳng, đổi hash |
| fast-forward vs `--no-ff` | Chỉ dời con trỏ vs ép merge commit giữ ranh giới tính năng |
| `reset` vs `revert` | Viết lại lịch sử (chưa push) vs commit đảo ngược (đã push) |
| `reset --soft` / `--mixed` / `--hard` | Giữ staging / về unstaged / mất thay đổi |
| `fetch` vs `pull` | Chỉ tải vs tải + tích hợp |
| `stash pop` vs `apply` | Áp dụng rồi xóa vs áp dụng, giữ lại |
| `--force` vs `--force-with-lease` | Luôn ghi đè vs chỉ khi remote chưa đổi |
| Branch vs fork | Cùng repo vs bản sao repo sang tài khoản khác |
| `PUT` vs `PATCH` | Thay toàn bộ, idempotent vs sửa một phần, không đảm bảo idempotent |
| `POST` vs `PUT` | Server chọn URI, không idempotent vs client chọn URI, idempotent |
| `401` vs `403` | Chưa xác thực vs không có quyền |
| `400` vs `422` | Sai cú pháp vs đúng cú pháp sai nghiệp vụ |
| `301/302` vs `307/308` | Có thể đổi method sang GET vs giữ method + body |
| `502` vs `504` | Upstream trả lỗi không hợp lệ vs upstream quá lâu |
| `no-cache` vs `no-store` | Lưu nhưng revalidate vs không lưu |
| Session vs JWT | Trạng thái ở server, dễ thu hồi vs trong token, khó thu hồi |
| HTTP/2 vs HTTP/3 | TCP, còn HOL blocking tầng TCP vs QUIC / UDP, hết HOL |

## 22. Bẫy hay gặp

| Triệu chứng | Nguyên nhân | Cách sửa | README |
|---|---|---|---|
| Đồng đội pull về bị lịch sử phân kỳ, commit lặp | Rebase branch đã chia sẻ | Chỉ rebase branch cá nhân; branch chung dùng merge / revert | [4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử) |
| `stash pop` conflict, stash vẫn còn trong list | Pop không xóa stash khi conflict | Giải conflict, `git add`, kiểm `git stash list` rồi `git stash drop` | [4.A](README.md#a-git-rebase-và-quản-lý-lịch-sử) |
| File mới vẫn nằm lại sau `git stash` | Stash mặc định bỏ qua untracked | `git stash -u` | [3.B](README.md#b-kịch-bản-2-thực-hành-git-nâng-cao-branch-stash-merge-rebase) |
| Commit người khác biến mất trên remote | `git push --force` lên branch chung | `--force-with-lease`, bật branch protection | — |
| Phải force push để sửa lỗi trên `main` | `reset --hard` commit đã push | `git revert` | — |
| Tưởng mất commit sau `reset --hard` | Commit vẫn trong reflog | `git reflog` → `git branch rescue <hash>` | — |
| Thêm vào `.gitignore` mà file vẫn bị theo dõi | File đã được track | `git rm --cached <file>` | — |
| Secret vẫn lộ dù đã xóa ở commit sau | Còn trong lịch sử | Thu hồi / đổi secret ngay | — |
| Commit "mất" sau khi rời detached HEAD | Commit không thuộc branch nào | `git switch -c <branch>` trước khi rời, hoặc reflog | — |
| Giải conflict khi rebase lấy nhầm phía | `--ours` lúc rebase là `main` | Nhớ ours / theirs đảo ngược khi rebase | — |
| Diff đỏ cả file | CRLF / LF lẫn lộn | `.gitattributes` với `* text=auto` | — |
| `git pull` dừng vì branch phân kỳ, hoặc sinh merge commit thừa | Chưa chọn cách tích hợp | `git pull --rebase` / `pull.rebase true` cho branch cá nhân | — |
| Field bị xóa sau khi `PUT` | Nhầm `PUT` (thay toàn bộ) với `PATCH` | Xem contract endpoint; sửa một phần dùng `PATCH` | [4.B](README.md#b-http-semantics-và-tính-đúng-đắn-của-api) |
| Nghĩ `DELETE` lần 2 trả 404 là không idempotent | Nhầm response với trạng thái | Idempotent xét trạng thái server | [4.B](README.md#b-http-semantics-và-tính-đúng-đắn-của-api) |
| Retry `POST` tạo đơn trùng | `POST` không idempotent | `Idempotency-Key` | [4.B](README.md#b-http-semantics-và-tính-đúng-đắn-của-api) |
| Crawler / prefetch làm đổi dữ liệu | Dùng `GET` để sửa / xóa | `GET` phải safe | — |
| Client nhận lỗi sai loại | Nhầm 401 và 403 | 401 chưa biết là ai, 403 biết nhưng không cho | — |
| Monitoring không thấy lỗi | Trả `200` kèm `{"success": false}` | Đúng status code + Problem Details | — |
| Lỗi validation báo như lỗi server | Trả `500` cho lỗi client | 4xx | — |
| Dữ liệu nhạy cảm vẫn nằm trong cache | Dùng `no-cache` thay vì `no-store` | `no-store` | — |
| API "được bảo vệ bằng CORS" vẫn bị gọi | CORS chỉ trình duyệt thực thi | Authentication / authorization | — |
| Trình duyệt từ chối response có cookie | `Allow-Origin: *` kèm credentials | Khai báo origin cụ thể | — |
| Sửa frontend mãi không hết lỗi CORS | Cấu hình phải ở server | Sửa server (hoặc proxy dev) | — |
| Cookie bị XSS đánh cắp / gửi qua HTTP / CSRF | Thiếu `HttpOnly` / `Secure` / `SameSite` | Đặt đủ ba thuộc tính | — |
| Body mất khi redirect `POST` | 301 / 302 cho phép đổi sang `GET` | `307` / `308` | — |
| Tin HTTPS là an toàn tuyệt đối | HTTPS chỉ bảo vệ đường truyền | Vẫn phải chống lỗ hổng ứng dụng | — |

## 23. Câu hỏi phỏng vấn

1. **`git merge` và `git rebase` khác nhau? Khi nào không được rebase?** Merge giữ lịch sử, tạo merge commit (trừ fast-forward); rebase replay commit lên đầu branch đích, hash mới. Không rebase commit đã push lên branch người khác đang dùng. → [3](#3-merge-và-rebase)
2. **Fast-forward và 3-way merge? Khi nào dùng `--no-ff`?** Fast-forward chỉ dời con trỏ; 3-way dùng tổ tiên chung tạo merge commit 2 cha. `--no-ff` khi muốn giữ ranh giới tính năng và revert cả tính năng một lần. → [3](#3-merge-và-rebase)
3. **Git lưu dữ liệu thế nào? Branch là gì?** Object blob / tree / commit định danh bằng hash, lịch sử là DAG; branch là con trỏ nhẹ tới một commit, HEAD trỏ branch hiện tại. → [1](#1-mô-hình-git-ba-vùng-object-dag)
4. **`reset` và `revert`? Commit lỗi đã push lên `main`?** Reset viết lại lịch sử; revert thêm commit đảo ngược. Đã push → `git revert` (merge commit: `-m 1`). → [4](#4-hoàn-tác-restore-reset-revert-reflog)
5. **`reset --soft`, `--mixed`, `--hard`?** Đều dời branch; soft giữ staging, mixed đưa về unstaged, hard mất thay đổi. → [4](#4-hoàn-tác-restore-reset-revert-reflog)
6. **Lỡ `reset --hard` mất commit, cứu được không?** Được nếu đã commit: `git reflog` (local, mặc định 90 ngày / 30 ngày với entry unreachable) → `git branch rescue <hash>`. Thay đổi chưa commit thì mất. → [4](#4-hoàn-tác-restore-reset-revert-reflog)
7. **`fetch` và `pull`?** Fetch chỉ tải về `origin/*`; pull = fetch + tích hợp (mặc định chỉ fast-forward, hoặc merge / rebase theo cấu hình). → [7](#7-remote-và-làm-việc-nhóm)
8. **Force push nên dùng gì?** `--force-with-lease`: chỉ ghi đè nếu remote chưa đổi; `main` bật branch protection. → [7](#7-remote-và-làm-việc-nhóm)
9. **Gặp conflict xử lý thế nào?** `git status` → sửa file, xóa marker → `git add` → `commit` / `rebase --continue`; build + test. Khi rebase, ours / theirs đảo ngược. → [6](#6-xử-lý-conflict)
10. **Đang code dở phải sửa bug gấp? Đưa hotfix sang `release`?** `git stash push -u` → sửa → `git stash pop`. Hotfix: `git cherry-pick -x <hash>`. → [5](#5-stash-và-cherry-pick)
11. **HTTP stateless nghĩa là gì?** Mỗi request độc lập; server không tự nhớ client giữa các request, trạng thái giữ bằng cookie / session / token. → [8](#8-request-response-url)
12. **Safe và idempotent? PUT, PATCH, POST?** Safe: không đổi trạng thái (GET, HEAD, OPTIONS). Idempotent: N lần như 1 lần (GET, PUT, DELETE). POST không idempotent, PUT thay toàn bộ, PATCH không đảm bảo. → [9](#9-http-methods-safe-idempotent)
13. **Retry `POST /orders` tạo 2 đơn. Xử lý?** Client gửi `Idempotency-Key`; server lưu key, gặp lại trả kết quả cũ. → [9](#9-http-methods-safe-idempotent)
14. **401 vs 403? 400, 409, 422?** 401 chưa xác thực, 403 không quyền; 400 sai cú pháp, 422 sai validation, 409 xung đột trạng thái. Body lỗi: Problem Details. → [10](#10-status-codes)
15. **`no-cache` vs `no-store`? ETag dùng làm gì?** `no-cache` lưu nhưng revalidate, `no-store` không lưu. ETag + `If-None-Match` → 304; + `If-Match` → 412 chống lost update. → [11](#11-headers-và-caching)
16. **Session cookie và JWT? Cookie đăng nhập cần thuộc tính gì?** Session lưu ở server, dễ thu hồi, rủi ro CSRF; JWT tự chứa, khó thu hồi. Cookie: `HttpOnly`, `Secure`, `SameSite`. → [12](#12-cookie-session-token)
17. **CORS là gì? Lỗi CORS sửa ở đâu? Có bảo vệ API không?** Server nới same-origin policy bằng header; preflight `OPTIONS` cho request không simple. Sửa ở server. Không bảo vệ API. → [13](#13-cors)
18. **HTTPS hoạt động thế nào? Vì sao cần certificate do CA ký?** TLS handshake: kiểm certificate theo chuỗi tới Root CA trong trust store, ECDHE ra session key, mã hóa đối xứng. Self-signed không được tin sẵn → cảnh báo, nguy cơ MITM. → [14](#14-https-và-tls)
19. **HTTP/2, HTTP/3 cải thiện gì?** HTTP/2: binary, multiplexing, HPACK, còn HOL ở TCP. HTTP/3: QUIC / UDP, hết HOL, kết nối nhanh, giữ kết nối khi đổi mạng. → [15](#15-http11-http2-http3)
20. **Gõ URL vào trình duyệt thì chuyện gì xảy ra?** DNS ra IP → TCP handshake → TLS handshake (HTTPS) → gửi request (method, header, body) → server trả status + header + body → trình duyệt render, có thể dùng cache theo `Cache-Control` / ETag. → [8](#8-request-response-url), [14](#14-https-và-tls)

## 24. Nguồn

- Pro Git book: https://git-scm.com/book/en/v2 · Git reference: https://git-scm.com/docs
- `git rebase`, `git merge`, `git reset`, `git revert`: https://git-scm.com/docs/git-rebase · https://git-scm.com/docs/git-merge · https://git-scm.com/docs/git-reset · https://git-scm.com/docs/git-revert
- `git stash`, `git reflog`, `git pull`: https://git-scm.com/docs/git-stash · https://git-scm.com/docs/git-reflog · https://git-scm.com/docs/git-pull
- gitignore, gitattributes: https://git-scm.com/docs/gitignore · https://git-scm.com/docs/gitattributes
- Conventional Commits: https://www.conventionalcommits.org/en/v1.0.0/
- RFC 9110 — HTTP Semantics: https://www.rfc-editor.org/rfc/rfc9110 · RFC 9111 — HTTP Caching: https://www.rfc-editor.org/rfc/rfc9111
- RFC 9113 (HTTP/2), RFC 9114 (HTTP/3): https://www.rfc-editor.org/rfc/rfc9113 · https://www.rfc-editor.org/rfc/rfc9114
- RFC 9457 — Problem Details: https://www.rfc-editor.org/rfc/rfc9457 · RFC 8446 — TLS 1.3: https://www.rfc-editor.org/rfc/rfc8446
- MDN — HTTP: https://developer.mozilla.org/en-US/docs/Web/HTTP · CORS: https://developer.mozilla.org/en-US/docs/Web/HTTP/CORS · Set-Cookie: https://developer.mozilla.org/en-US/docs/Web/HTTP/Headers/Set-Cookie
