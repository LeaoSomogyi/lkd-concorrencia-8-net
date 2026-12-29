# lkd-concorrencia-8-net — Concorrência com async/await (ASP.NET Core 10)

[![CI](https://github.com/LeaoSomogyi/lkd-concorrencia-8-net/actions/workflows/ci.yml/badge.svg)](https://github.com/LeaoSomogyi/lkd-concorrencia-8-net/actions/workflows/ci.yml)

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![ASP.NET Core 10](https://img.shields.io/badge/ASP.NET%20Core-10%20MVC%20%2B%20Controllers-512BD4)
![MongoDB 8](https://img.shields.io/badge/MongoDB-8-47A248?logo=mongodb&logoColor=white)
![k6](https://img.shields.io/badge/k6-load%20test-7D64FF?logo=k6&logoColor=white)
![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)

Este repositório faz parte da série **"ASP.NET Core vs Spring Boot"** que publico no LinkedIn. A ideia **não** é eleger
um vencedor, e sim mostrar os pontos fortes de cada stack implementando **exatamente o mesmo contrato HTTP** dos dois lados.
Este é o **post #8: concorrência**.

Uma API passa a maior parte do tempo **esperando**: o banco, outro serviço. As duas stacks resolveram o mesmo problema, não
prender uma thread do sistema operacional durante a espera, em lugares diferentes:

- **O Java mudou a thread.** Com virtual threads, o código continua bloqueante, e quem solta a thread é a JVM.
- **O .NET mudou o código.** Com `async`/`await`, o compilador corta o método em cada `await`, e a thread volta para o pool.

> **Os fornecedores deste repo são simulados.** Não há chamada de rede: cada "serviço externo" é uma espera dentro do próprio
> processo. Clientes HTTP, retry e circuit breaker são assunto do post #16.

Repos:

- Este repo (.NET 10, async/await): <https://github.com/LeaoSomogyi/lkd-concorrencia-8-net>
- Repo irmão (Java 25 / Spring Boot 4.2, virtual threads): <https://github.com/LeaoSomogyi/lkd-concorrencia-8-java>
- Repo central da série: <https://github.com/LeaoSomogyi/lkd-java-vs-net-posts>

---

## Sumário

1. [O que este repo demonstra](#1-o-que-este-repo-demonstra)
2. [Duas respostas para o mesmo problema](#2-duas-respostas-para-o-mesmo-problema)
3. [Arquitetura](#3-arquitetura)
4. [Como rodar](#4-como-rodar)
5. [Tour pelo código](#5-tour-pelo-código)
6. [O modo errado, para comparar](#6-o-modo-errado-para-comparar)
7. [Prazo, cancelamento e o cliente que desiste](#7-prazo-cancelamento-e-o-cliente-que-desiste)
8. [Dois jeitos de limitar](#8-dois-jeitos-de-limitar)
9. [Quando isto NÃO ajuda](#9-quando-isto-não-ajuda)
10. [Pegadinhas](#10-pegadinhas)
11. [Lado a lado com o Spring Boot](#11-lado-a-lado-com-o-spring-boot)
12. [O que o .NET não tem pronto (e tudo bem)](#12-o-que-o-net-não-tem-pronto-e-tudo-bem)
13. [E o runtime async do .NET 11?](#13-e-o-runtime-async-do-net-11)
14. [Testes](#14-testes)
15. [Performance (k6)](#15-performance-k6)
16. [Estrutura de pastas](#16-estrutura-de-pastas)
17. [Licença](#17-licença)

---

## 1. O que este repo demonstra

| Peça | Endpoint | O que mostra |
|---|---|---|
| 1 | `GET /api/concurrency/threads` | Em que thread a requisição roda, antes e depois de uma espera |
| 2 | `GET /api/products/{id}/availability` | A espera que não prende uma thread, e o modo errado ligável por variável |
| 3 | `GET /api/products/{id}/quote` | Três fornecedores em paralelo com `Task.WhenAll` |
| 4 | `GET /api/products/{id}/quote` | O correlation id chega sozinho às tarefas paralelas (`AsyncLocal`) |
| 5 | `GET /api/products/{id}/quote?slow=true` | Prazo, resposta parcial e cancelamento |
| 6 | `POST /api/products/{id}/labels` | No máximo 2 por vez, e o resto **espera** (`SemaphoreSlim`) |
| 7 | `GET /api/products/export` | 2 rodando, 2 na fila, e o resto recebe **503** (`AddRateLimiter`) |

O CRUD, a paginação e o acesso ao Mongo são os do [post #7](https://github.com/LeaoSomogyi/lkd-acesso-dados-7-net), que explica
cada um. **Nenhum pacote novo**: tudo o que o post usa já vem no .NET e no ASP.NET Core.

## 2. Duas respostas para o mesmo problema

A mesma requisição, com 200 ms de espera no meio. No Java, a virtual thread **desmonta** da thread do sistema (o *carrier*) e
depois monta em outra:

```mermaid
sequenceDiagram
    participant V as Virtual thread
    participant C1 as Carrier 1
    participant C2 as Carrier 2
    Note over V,C2: Java: a requisição tem UMA virtual thread, do começo ao fim
    V->>C1: monta e roda o controller
    V->>V: Thread.sleep(200)
    C1-->>V: desmonta, e o carrier atende outra requisição
    Note over V: a pilha fica guardada no heap
    V->>C2: acorda e monta no carrier que estiver livre
    C2-->>V: termina a resposta, ainda na mesma virtual thread
```

No .NET não existe "a thread da requisição". O que sobrevive à espera é um objeto pequeno, com o ponto em que o método parou:

```mermaid
sequenceDiagram
    participant T1 as Thread 8 do pool
    participant M as Máquina de estados
    participant T2 as Thread 12 do pool
    Note over T1,T2: .NET: a requisição passa de thread em thread
    T1->>M: roda até o await Task.Delay(200)
    M-->>T1: guarda onde parou, e a thread volta para o pool
    Note over M: nenhuma thread esperando
    M->>T2: o timer disparou e o resto do método entra na fila
    T2-->>T2: termina a resposta
```

A peça 1 deixa isso visível: `curl -s http://localhost:8082/api/concurrency/threads | jq`. No Java, `sameThread` é sempre `true`.
Aqui pode dar `true` ou `false`: quem continua é qualquer thread livre do pool, e às vezes é a mesma. Por isso nenhum teste
confere esse valor.

| | Virtual threads (Java) | async/await (.NET) |
|---|---|---|
| O código muda? | Não: `Thread.sleep` e driver síncrono continuam iguais | Sim: `async` do controller ao driver |
| Quem solta a thread | A JVM, em qualquer chamada bloqueante | O `await` |
| Dá para ver onde espera? | Não, a assinatura é a mesma | Sim: `Task` na assinatura e `await` na linha |
| O jeito clássico de estragar | Esquecer de ligar (o padrão do Boot é desligado) | Um `.Result` no meio do caminho |

## 3. Arquitetura

```mermaid
flowchart LR
    Client(["Cliente HTTP"]) --> MW["CorrelationIdMiddleware<br/>preenche o AsyncLocal"]
    MW --> RL["UseRateLimiter<br/>só no export: 2 + 2"]
    RL --> PC["ProductsController"]
    MW --> CC["ConcurrencyController<br/>threads e counters"]
    PC --> AS["AvailabilityService"] --> SG["StockGateway<br/>200 ms"]
    PC --> QS["QuoteService<br/>prazo de 500 ms"] --> SP["SupplierGateway x3<br/>100, 150 e 200 ms"]
    PC --> LS["LabelService"] --> LP["LabelPrinter<br/>SemaphoreSlim(2, 2)"]
    PC --> ES["ExportService<br/>1000 ms"]
    PC --> PS["ProductService<br/>CRUD"]
    SG --> SL["SimulatedLatency<br/>o único que conhece o modo"]
    SP --> SL
    LP --> SL
    ES --> SL
    CC --> SL
```

Todos os services leem o produto pelo `IProductRepository`, que ficou fora do desenho para não virar um novelo.

## 4. Como rodar

**Pré-requisito: só Docker** (com Docker Compose v2).

```bash
docker compose up --build
```

- API: <http://localhost:8082>
- **Swagger UI: <http://localhost:8082/swagger>** (documento em <http://localhost:8082/openapi/v1.json>)
- MongoDB em `localhost:27017`. Porta ocupada? `MONGO_PORT=27018 docker compose up --build`
- API key: `lkd-demo-key` (troque com `API_KEY=minha-chave docker compose up --build`)

> Sem Docker, com o .NET 10 SDK e um Mongo local: `dotnet run --project src/Lkd.Concorrencia.Api`. Nesse modo o log está em
> `Debug`, e cada fornecedor aparece com o correlation id da requisição.

### Testando pelo Swagger

1. Abra <http://localhost:8082/swagger> e clique em **Authorize**.
2. Informe `lkd-demo-key`, confirme e feche a janela.
3. Em **POST /api/products**, **Try it out** → **Execute**. Copie o `id` e use no `quote` e no `labels`.

### Todos os endpoints, com `curl`

```bash
BASE=http://localhost:8082
KEY='X-Api-Key: lkd-demo-key'
CT='Content-Type: application/json'

curl -s $BASE/health

# Um produto para brincar (201). Guarde o id.
ID=$(curl -s -X POST $BASE/api/products -H "$CT" -H "$KEY" \
  -d '{"name":"Teclado","sku":"KB-001","price":199.90,"stock":10}' | jq -r .id)

# Peça 1: rode algumas vezes e olhe o sameThread
curl -s $BASE/api/concurrency/threads

# Peça 2: 200 ms de espera
curl -s $BASE/api/products/$ID/availability

# Peça 3: em paralelo leva o tempo do mais lento; em sequência, a soma
curl -s $BASE/api/products/$ID/quote
curl -s "$BASE/api/products/$ID/quote?mode=sequential"
curl -s "$BASE/api/products/$ID/quote?mode=turbo"              # 400, errors.mode

# Peça 4: o mesmo id nas três ofertas
curl -s $BASE/api/products/$ID/quote -H 'X-Correlation-Id: ola-123'

# Peça 5: o beta demora 3 s, o prazo é 500 ms, e a resposta sai parcial
curl -s "$BASE/api/products/$ID/quote?slow=true"
curl -s $BASE/api/concurrency/counters

# Peça 6: 6 etiquetas ao mesmo tempo. Todas dão 200; olhe o concurrent e o waitedMs
for i in 1 2 3 4 5 6; do curl -s -w '\n' -X POST -H "$KEY" $BASE/api/products/$ID/labels & done; wait

# Peça 7: 6 exportações ao mesmo tempo. 4 dão 200 e 2 dão 503
for i in 1 2 3 4 5 6; do curl -s -o /dev/null -w '%{http_code}\n' $BASE/api/products/export & done; wait

# O CRUD de sempre
curl -s "$BASE/api/products?page=0&size=5&sort=price,desc"
curl -s $BASE/api/products/$ID
curl -s -X PUT $BASE/api/products/$ID -H "$CT" -H "$KEY" \
  -d '{"name":"Teclado 2","sku":"KB-001","price":149.90,"stock":5,"version":0}'
curl -s -i -X DELETE $BASE/api/products/$ID -H "$KEY"
```

O [`scripts/smoke.sh`](scripts/smoke.sh) confere o contrato inteiro e é o mesmo arquivo, byte a byte, do repo Java:
`BASE_URL=http://localhost:8082 ./scripts/smoke.sh`.

## 5. Tour pelo código

| Peça | Arquivo | O que faz |
|---|---|---|
| 1 | [`Controllers/ConcurrencyController.cs`](src/Lkd.Concorrencia.Api/Controllers/ConcurrencyController.cs) | Anota a thread, espera, anota de novo |
| 2 | [`Services/SimulatedLatency.cs`](src/Lkd.Concorrencia.Api/Services/SimulatedLatency.cs) | **O coração do post:** o `await` certo e o bloqueio errado, lado a lado |
| 2 | [`Services/AvailabilityService.cs`](src/Lkd.Concorrencia.Api/Services/AvailabilityService.cs) | Uma ida ao Mongo e uma espera, sem prender thread |
| 3 e 5 | [`Services/QuoteService.cs`](src/Lkd.Concorrencia.Api/Services/QuoteService.cs) | `Task.WhenAll`, prazo e a decisão "foi o prazo ou foi o cliente?" |
| 3, 4 e 5 | [`Services/SupplierGateway.cs`](src/Lkd.Concorrencia.Api/Services/SupplierGateway.cs) | Um fornecedor simulado, com os contadores |
| 4 | [`Web/CorrelationContext.cs`](src/Lkd.Concorrencia.Api/Web/CorrelationContext.cs) · [`CorrelationIdMiddleware.cs`](src/Lkd.Concorrencia.Api/Web/CorrelationIdMiddleware.cs) | O `AsyncLocal` e quem o preenche |
| 6 | [`Services/LabelPrinter.cs`](src/Lkd.Concorrencia.Api/Services/LabelPrinter.cs) | O limite que faz esperar |
| 7 | [`Web/ExportLimiter.cs`](src/Lkd.Concorrencia.Api/Web/ExportLimiter.cs) | O limite que rejeita, e o corpo do 503 |
| 7 | [`Program.cs`](src/Lkd.Concorrencia.Api/Program.cs) | `UseRateLimiter` depois do `UseRouting` |

## 6. O modo errado, para comparar

O erro mais comum com `async` é chamar um método assíncrono e bloquear a thread até ele acabar:

```csharp
await Task.Delay(200, cancellationToken);                          // certo: a thread vai atender outra requisição
Task.Delay(200, cancellationToken).GetAwaiter().GetResult();       // errado: a thread fica parada 200 ms
```

`.Result` e `.Wait()` fazem o mesmo. Compila, passa nos testes e funciona com um usuário. Com muitos, as threads do pool acabam e
as requisições ficam na fila: é a *thread pool starvation*.

O pool começa com uma thread por CPU (2 no container deste repo). O .NET percebe que uma thread bloqueou numa `Task` e cria outras
para compensar, mas aos poucos. Para ver, ligue o modo errado:

```bash
BLOCKING_CALLS=true docker compose up -d --force-recreate app
curl -s http://localhost:8082/api/concurrency/threads          # "mode":"blocking", sameThread sempre true
curl -s http://localhost:8082/api/products/$ID/quote           # "parallel" só no nome: olhe o elapsedMs
```

**A conta do teto.** Se a espera prende a thread, a vazão máxima é `threads / tempo de espera`. No Tomcat clássico, 200 threads e
200 ms dão 200 / 0,2 s = **1.000 req/s**, com a CPU parada. Aqui não dá para fazer a mesma conta, porque o número de threads muda
durante a carga. Sem prender thread, o teto passa a ser o número de clientes: 1.000 usuários do k6 / 0,2 s = 5.000 req/s.

O `quote` mostra um segundo efeito: **`Task.WhenAll` não cria paralelismo**, só espera tarefas que já começaram. Se cada chamada
bloqueia antes de devolver a `Task`, a segunda só começa quando a primeira termina, e o tempo vira a soma: perto de 450 ms, e não
de 200.

## 7. Prazo, cancelamento e o cliente que desiste

No .NET, cancelar é cooperativo: um `CancellationToken` vai de método em método, e quem está esperando para quando ele é
acionado. O `quote` junta dois motivos num token só:

```csharp
using var deadline = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);   // o cliente desistiu
deadline.CancelAfter(Deadline);                                                         // ou passaram 500 ms
```

Os dois chegam como a **mesma** `OperationCanceledException`, e merecem respostas diferentes:

| Quem cancelou | O que acontece |
|---|---|
| **O prazo** | A oferta sai `TIMEOUT`, `complete` vira `false` e a resposta é **200**. Resposta parcial é decisão de negócio |
| **O cliente** | Não há para quem responder. A exceção sobe, e o `UseExceptionHandler` encerra com 499, sem passar pelo `GlobalExceptionHandler` |

**O cliente que desiste.** O parâmetro `CancellationToken` de uma action é o `HttpContext.RequestAborted`: o MVC o preenche, e ele é
acionado quando a conexão fecha. Experimente:

```bash
curl -s http://localhost:8082/api/concurrency/counters
curl -s --max-time 1 "http://localhost:8082/api/products/$ID/quote?mode=sequential&slow=true"
sleep 4
curl -s http://localhost:8082/api/concurrency/counters
```

| Depois do `curl` que desistiu | `started` | `completed` | `cancelled` |
|---|---|---|---|
| Este repo | +2 | +1 | +1 |
| Repo Java | +3 | +3 | +0 |

Aqui o `alfa` terminou, o `beta` parou no meio e o `gama` nem começou. No Spring MVC a API de servlet não avisa que o cliente foi
embora, e o trabalho vai até o fim; lá, a defesa é o prazo. O CI de cada repo confere a sua linha da tabela.

O token só funciona se for repassado. Um método no meio do caminho que não o recebe quebra a corrente, sem erro nenhum.

## 8. Dois jeitos de limitar

Não prender thread não significa que o resto do mundo aguenta tudo de uma vez. Este repo limita de duas formas:

| | Esperar a vez (`labels`) | Rejeitar o excesso (`export`) |
|---|---|---|
| Como | `SemaphoreSlim(2, 2)` no `LabelPrinter` | `AddConcurrencyLimiter`, 2 rodando + 2 na fila |
| Onde age | Em volta de um trecho de código | Na porta, antes do controller |
| 6 ao mesmo tempo | 6x 200, em três levas | 4x 200 e 2x 503 com `Retry-After: 1` |
| Tamanho da fila | Sem limite | Limitado |
| Quando usar | A espera é curta e todos precisam ser atendidos | O trabalho é caro, e é melhor avisar logo do que deixar esperando |

O perigo do primeiro é a fila crescer sem ninguém ver. O do segundo é o cliente não saber o que fazer com o 503; por isso o
`Retry-After`.

O limitador do export é quase só configuração:

```csharp
options.AddConcurrencyLimiter("export", limiter =>
{
    limiter.PermitLimit = 2;
    limiter.QueueLimit = 2;
    limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
});
```

Os dois limites valem **por instância do app**. Com três réplicas, são três vezes mais.

## 9. Quando isto NÃO ajuda

- **Trabalho de CPU.** `await` libera a thread enquanto ela **espera**. Calcular hash, comprimir ou gerar PDF não é esperar: 2 CPUs
  continuam sendo 2, com `async`, com virtual threads ou sem nada disso.
- **O gargalo muda de lugar.** Sem o limite de threads, 1.000 requisições chegam juntas ao banco. O próximo teto é o pool de
  conexões do Mongo (**100** por padrão nos dois drivers) e, depois, a memória. Às vezes o limite de threads estava protegendo
  alguém, e agora quem protege é você: ver a seção anterior.
- **Uma requisição sozinha não fica mais rápida.** O `availability` leva os mesmos 200 ms. O ganho é quantas cabem ao mesmo tempo.
  Quem encurta uma requisição é o fan-out.

## 10. Pegadinhas

1. **`.Result`, `.Wait()` e `GetAwaiter().GetResult()` prendem a thread do pool.** Um só, num caminho movimentado, basta.
2. **`Task.WhenAll` com método que bloqueia vira sequencial.** Tem teste: `BlockingModeTests`.
3. **Esquecer de repassar o `CancellationToken` é não cancelar.** Não dá erro: o trabalho só continua.
4. **`UseRateLimiter` antes do `UseRouting` ignora o `[EnableRateLimiting]`.** O endpoint ainda não foi escolhido, e tudo passa.
5. **`OperationCanceledException` tem dois donos**, o prazo e o cliente. Capturar sem perguntar qual foi responde "timeout" para quem
   já foi embora.
6. **`WaitAsync` dentro do `try`** faz o `finally` devolver uma vaga que nunca foi pega, se a espera for cancelada. O limite de 2
   vira 3, ou estoura uma `SemaphoreFullException`.
7. **`AsyncLocal` desce, não sobe.** O valor posto por um método `async` não volta para quem o chamou.
8. **`lock` não aceita `await` dentro.** O compilador recusa; a alternativa é o `SemaphoreSlim`.
9. **Semáforo em serviço scoped não limita nada:** cada requisição ganharia o seu. O `LabelPrinter` é singleton.
10. **`ConfigureAwait(false)` não muda nada na API.** O ASP.NET Core não tem `SynchronizationContext`. O conselho continua valendo
    para bibliotecas usadas em outros tipos de app.
11. **O 503 do rate limiter nasce sem corpo e fora do MVC.** O ProblemDetails do contrato é escrito no `OnRejected`.
12. **Um fornecedor que falha não cancela os outros.** O `Task.WhenAll` espera todos e só então lança a exceção. Quem quer desistir
    cedo precisa cancelar o token.

## 11. Lado a lado com o Spring Boot

| ASP.NET Core 10 | Spring Boot 4.2 / Java 25 |
|---|---|
| `async`/`await` na cadeia toda | `spring.threads.virtual.enabled=true` |
| `await Task.Delay` | `Thread.sleep` |
| `Task.WhenAll` | `newVirtualThreadPerTaskExecutor` + `invokeAll` |
| `CancelAfter` | `invokeAll(tasks, timeout)` |
| `CancellationToken` | interrupção da thread |
| `AsyncLocal` | `MDC` / `ThreadLocal` |
| (sem equivalente direto) | `ScopedValue` |
| `Task.WhenAll` + token ligado | `StructuredTaskScope` (preview no Java 25) |
| `SemaphoreSlim` | `@ConcurrencyLimit` |
| `AddRateLimiter` | (à mão) interceptor + `Semaphore` |
| `lock` / `SemaphoreSlim` | `synchronized` / `ReentrantLock` |
| thread do `ThreadPool` | carrier (`ForkJoinPool`) |

### Pronto x à mão, nos dois sentidos

| Recurso | ASP.NET Core | Spring Boot |
|---|---|---|
| Limitar um método qualquer a N execuções | À mão: `SemaphoreSlim`, `try` e `finally` | **Pronto:** `@ConcurrencyLimit(2)` |
| Limite na porta, com fila limitada e rejeição | **Pronto:** `AddConcurrencyLimiter` | À mão: interceptor com `Semaphore` e contador |
| Contexto nas tarefas paralelas | **Pronto:** `AsyncLocal` | À mão: copiar o `MDC` para a outra thread |
| Cancelar quando o cliente desiste | **Pronto:** o `CancellationToken` da action | O servlet não avisa; a defesa é o prazo |
| Ligar tudo sem mexer no código | À mão: `async` do controller ao driver | **Pronto:** uma propriedade |

## 12. O que o .NET não tem pronto (e tudo bem)

**Limite por anotação em método.** No Spring é `@ConcurrencyLimit(2)` em cima do método. Aqui o
[`LabelPrinter`](src/Lkd.Concorrencia.Api/Services/LabelPrinter.cs) tem um `SemaphoreSlim`, um `try` e um `finally`, e a ordem deles
importa (pegadinha 6). Em troca, não há proxy: a chamada de dentro da própria classe também respeita o limite, e no Spring não.

**Ligar sem mexer no código.** No Spring Boot é uma propriedade, e o controller, o driver síncrono e o `Thread.sleep` continuam como
estão. Aqui o `async` precisa ir do controller ao driver, e um elo bloqueante estraga a corrente. Em troca, a assinatura conta onde
o código espera, e o cancelamento vai pelo mesmo caminho.

No outro sentido, o repo Java tem a seção **"O que o Spring não tem pronto (e tudo bem)"**: fila limitada, contexto nas tarefas
paralelas e cancelamento pelo cliente. ([lkd-concorrencia-8-java](https://github.com/LeaoSomogyi/lkd-concorrencia-8-java))

## 13. E o runtime async do .NET 11?

Hoje quem corta o método em cada `await` é o **compilador**: ele gera uma máquina de estados. No .NET 11 (novembro de 2026), o
**runtime** pode assumir esse trabalho. O código não muda: os mesmos `async` e `await`. A promessa é menos alocação por `await` e um
diagnóstico melhor, e bibliotecas do próprio ASP.NET Core 11
[já são compiladas assim](https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-11?view=aspnetcore-11.0). No código do
app, é um recurso em [preview](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/runtime-async), que se liga por projeto.

É a parte do trabalho que fica mais parecida com a das virtual threads, com o runtime cuidando da suspensão. A diferença que
importa para quem escreve continua: no .NET a espera aparece no código. A série segue no .NET 10, que é a versão LTS.

## 14. Testes

Pré-requisito: .NET 10 SDK.

```bash
dotnet test
```

Nenhum Mongo é necessário: a API sobe inteira com `WebApplicationFactory<Program>` e um repository em memória. Os testes rodam em
série, e os de tempo usam margens largas, porque a máquina do CI oscila.

| Arquivo | O que cobre |
|---|---|
| `ThreadsTests` | O formato da resposta. O valor de `sameThread` não: é loteria |
| `AvailabilityTests` | Com e sem estoque, 404 e 6 ao mesmo tempo sem limite |
| `QuoteTests` | Paralelo x soma, ordem, preços, `mode` inválido, contexto e prazo |
| `ClientAbortTests` | O cliente cancela: o fornecedor atual para, e o seguinte nem começa |
| `BlockingModeTests` | No modo errado, o `Task.WhenAll` leva a soma, e a requisição não sai da thread |
| `CorrelationContextTests` | O `AsyncLocal` atravessa `await`, `Task.Run` e `Task.WhenAll`; desce e não sobe |
| `LabelsTests` | Nunca mais de 2, e desistir na fila não devolve vaga alheia |
| `ExportTests` | 4x 200 e 2x 503, e a vaga devolvida depois de sucesso e de exceção |
| `ProductsTests` · `PagingTests` · `ValidationTests` · `ErrorTests` | O que veio dos posts anteriores |
| `OpenApiTests` · `StartupTests` | O documento OpenAPI; o app não sobe sem chave; o modo padrão é `async` |

Os demais (`ProductQueriesTests`, `ProductDocumentTests`, `PageRequestParserTests`...) também vêm do post #7.

> O CI roda `dotnet test`, sobe o compose, executa o smoke contra um Mongo real, confere a conta do cliente que desistiu e repete o
> `quote` no modo errado.

## 15. Performance (k6)

O [`perf/load.js`](perf/load.js), idêntico nos dois repos, roda dois cenários, um depois do outro:

| Cenário | Carga | Alvo | Teto teórico |
|---|---|---|---|
| `wait` | 1.000 VUs por 30 s | `availability` (200 ms de espera) | 1.000 / 0,2 s = 5.000 req/s |
| `fanout` | 200 VUs por 20 s | `quote` (três esperas em paralelo) | 200 / 0,2 s = 1.000 req/s |

Chegar perto do teto quer dizer que a espera não custou thread. **Não é corrida de velocidade**, e o teto é o mesmo nos dois repos.

```bash
mkdir -p perf/results
docker compose up --build -d --wait mongo app
docker compose --profile perf run --rm k6

# O modo errado: recria só o app e guarda o resultado com outro nome
BLOCKING_CALLS=true docker compose up -d --force-recreate app
STACK=aspnetcore-10-blocking docker compose --profile perf run --rm --no-deps k6

docker compose down -v
```

O `--no-deps` importa: sem ele, o `run` recriaria o app no modo padrão. Os resultados saem em
`perf/results/summary-aspnetcore-10.json` e `summary-aspnetcore-10-blocking.json`. No modo errado, os limites do k6 podem reprovar: é
o resultado, e não um defeito do teste. Se a máquina reclamar de descritores com 1.000 conexões, use `ulimit -n 10240`.

### Resultados

Medido em 28/12/2026 num Apple M5 (Docker 29.9.3 com 10 CPUs e 8 GB; 2 CPUs e 1 GB por app), Java 25 + Spring Boot 4.2.1, .NET 10 + ASP.NET Core 10, `mongo:8`, k6 2.4.0 em container, um app de cada vez, sem outros containers na máquina.

Mediana das rodadas 2 a 5 (modos certos) e 2 a 3 (modos errados), com `down -v` entre rodadas; a rodada 1 é warmup. O req/s divide as requisições pela duração nominal do cenário (30 s e 20 s). Os percentis incluem as respostas com erro, que são rápidas.

| Modo | Espera: req/s com sucesso (mín–máx) | Espera: p50 | Espera: p95 | Espera: p99 (mín–máx) | Fan-out: req/s | Fan-out: p50 / p95 / p99 | Cotações incompletas | Erros HTTP | Pico de memória |
|---|---|---|---|---|---|---|---|---|---|
| ASP.NET Core 10, async | 4.872 (4.856–4.892) | 203 ms | 214 ms | 245 (237–247) ms | 974 (970–980) | 205 / 214 / 235 ms | 0 | 0 | 157 MiB |
| ASP.NET Core 10, bloqueante | 935 (867–1.004) | 979 ms | 2.076 ms | 4.471 (4.352–4.590) ms | 434 (433–434) | 460 / 481 / 629 ms | 1 | 0 | 235 MiB |
| Spring Boot 4, virtual threads | 4.649 (4.584–4.708) | 205 ms | 237 ms | 349 (303–421) ms | 953 (937–957) | 209 / 222 / 255 ms | 0 | 0 | 789 MiB |
| Spring Boot 4, 200 threads (o padrão) | 1.012 (1.012–1.013) | 1.019 ms | 1.142 ms | 1.171 (1.134–1.208) ms | 971 (971–971) | 204 / 212 / 266 ms | 0 | 0 | 545 MiB |

**A fila do driver .NET:** por padrão, o driver aceita 5 vezes o pool (500) esperando uma conexão e recusa o excedente com `MongoWaitQueueFullException` (conferido no log do modo `async`). O driver Java não recusou. O repo .NET passou a usar fila de 10.000, com o mesmo pool de 100. Antes e depois, pela mesma regra de mediana:

| Modo ASP.NET Core | Fila do driver | Espera: req/s com sucesso | Espera: p95 | Espera: p99 | Erros HTTP |
|---|---|---|---|---|---|
| async | 500 (padrão) | 4.666 | 219 ms | 241 ms | 4.177 |
| async | 10.000 | 4.872 | 214 ms | 245 ms | 0 |
| bloqueante | 500 (padrão) | 548 | 1.703 ms | 2.973 ms | 39.950 |
| bloqueante | 10.000 | 935 | 2.076 ms | 4.471 ms | 0 |

Rodada fria (logo após `down -v`) e quente (a seguinte, no mesmo container):

| Modo | Rodada | Espera: req/s com sucesso | Espera: p95 | Espera: p99 | Fan-out: req/s | Fan-out: p95 | Erros HTTP |
|---|---|---|---|---|---|---|---|
| ASP.NET Core 10, async | fria | 4.816 | 221 ms | 237 ms | 973 | 216 ms | 0 |
| ASP.NET Core 10, async | quente | 4.814 | 221 ms | 230 ms | 976 | 215 ms | 0 |
| ASP.NET Core 10, bloqueante | fria | 907 | 2.151 ms | 4.627 ms | 436 | 490 ms | 0 |
| ASP.NET Core 10, bloqueante | quente | 1.097 | 1.153 ms | 1.412 ms | 440 | 494 ms | 0 |
| Spring Boot 4, virtual threads | fria | 4.563 | 241 ms | 285 ms | 948 | 224 ms | 0 |
| Spring Boot 4, virtual threads | quente | 4.758 | 230 ms | 245 ms | 959 | 218 ms | 0 |
| Spring Boot 4, 200 threads (o padrão) | fria | 1.011 | 1.153 ms | 1.217 ms | 967 | 214 ms | 0 |
| Spring Boot 4, 200 threads (o padrão) | quente | 1.013 | 1.203 ms | 1.218 ms | 970 | 214 ms | 0 |

## 16. Estrutura de pastas

```text
lkd-concorrencia-8-net/
├── Lkd.Concorrencia.sln
├── Directory.Build.props          # TFM, nullable, implicit usings, metadados
├── Directory.Packages.props       # CPM: as versões dos pacotes, num lugar só
├── Dockerfile                     # multi-stage: sdk:10.0 -> aspnet:10.0, usuário não-root
├── docker-compose.yml             # mongo + app + k6 no profile "perf"
├── perf/
│   ├── load.js                    # k6 (idêntico ao do repo Java)
│   └── results/                   # summary-<stack>.json (gerado)
├── scripts/
│   └── smoke.sh                   # smoke test do contrato (idêntico ao do repo Java)
├── src/
│   └── Lkd.Concorrencia.Api/
│       ├── Program.cs             # registro dos serviços e a ordem do pipeline
│       ├── Configuration/         # AppOptions (e o BlockingCalls), JSON, Mongo, OpenAPI
│       ├── Controllers/           # Products, Concurrency, Health
│       ├── Domain/                # Product e exceções
│       ├── Dtos/                  # requests (com as regras), respostas e mapeamento
│       ├── Paging/                # PageRequest, parser, lista branca do sort
│       ├── Repositories/          # MongoProductRepository, consultas, índices
│       ├── Services/              # o tema do post: latência, fornecedores, cotação, etiquetas, exportação
│       ├── Validation/            # [DecimalDigits]
│       └── Web/                   # rate limiter, contexto, correlation id, erros, API key
└── tests/
    └── Lkd.Concorrencia.Tests/
        ├── Infrastructure/        # ApiFactory, relógio, repository em memória
        └── *Tests.cs              # ver "Testes"
```

## 17. Licença

Distribuído sob a licença [MIT](LICENSE). © 2026 Leão Somogyi.
