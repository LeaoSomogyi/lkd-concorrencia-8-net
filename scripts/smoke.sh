#!/usr/bin/env bash
# Smoke test do contrato HTTP — IDÊNTICO nos repos -java e -net.
# Uso: BASE_URL=http://localhost:8081 ./scripts/smoke.sh
set -euo pipefail
BASE_URL="${BASE_URL:-http://localhost:8080}"
API_KEY="${API_KEY:-lkd-demo-key}"
RUN="${RUN:-$(date +%s)}"   # SKUs e nomes únicos por execução (o índice sku_unique recusa repetidos)
fail() { echo "❌ $1" >&2; exit 1; }   # stderr: também aparece quando falha dentro de $(create ...)
ok()   { echo "✅ $1"; }

echo "Aguardando $BASE_URL/health ..."
for i in $(seq 1 60); do
  if curl -fsS "$BASE_URL/health" >/dev/null 2>&1; then break; fi
  sleep 2
  [ "$i" = 60 ] && fail "app não respondeu /health em 120s"
done
ok "/health ($(curl -fsS "$BASE_URL/health" | jq -r .stack))"

hdr=$(mktemp); body=$(mktemp)
ct='Content-Type: application/json'
get() { curl -s -o "$body" -D "$hdr" -w '%{http_code}' "$BASE_URL$1"; }
send() { # send <método> <rota> <corpo>  (com a chave)
  curl -s -o "$body" -D "$hdr" -w '%{http_code}' -X "$1" -H "$ct" -H "X-Api-Key: $API_KEY" --data-binary "$3" "$BASE_URL$2"
}
problem() { # problem <status> <title>: o ProblemDetails padrão da série (post 6)
  grep -qi '^content-type: application/problem+json' "$hdr" || fail "Content-Type não é problem+json ($1): $(grep -i '^content-type' "$hdr" || true)"
  jq -e --argjson s "$1" --arg t "$2" '.status == $s and .title == $t
    and (.type | startswith("https://tools.ietf.org/html/rfc9110#section-"))
    and (.instance | startswith("/")) and (.correlationId | length > 0)' "$body" >/dev/null \
    || fail "ProblemDetails inesperado (esperado $1 \"$2\"): $(cat "$body")"
}
errors() { # errors <json esperado>: compara o campo errors como conjunto
  jq -e --argjson e "$1" '(.errors | with_entries(.value |= sort)) == ($e | with_entries(.value |= sort))' "$body" >/dev/null \
    || fail "errors inesperado. Esperado: $1. Veio: $(jq -c .errors "$body")"
}
create() { # create <nome> <sku> <preço> <estoque> -> imprime o id
  code=$(send POST /api/products "{\"name\":\"$1\",\"sku\":\"$2\",\"price\":$3,\"stock\":$4}")
  [ "$code" = 201 ] || fail "POST $2 devolveu $code: $(cat "$body")"
  jq -r .id "$body"
}

# between <campo> <mínimo> <máximo>: tempo medido pelo servidor, em ms (com folga para a máquina do CI)
between() {
  jq -e --arg f "$1" --argjson lo "$2" --argjson hi "$3" '.[$f] >= $lo and .[$f] < $hi' "$body" >/dev/null \
    || fail "$1 fora da faixa [$2, $3): $(cat "$body")"
}
counter() { curl -s "$BASE_URL/api/concurrency/counters" | jq -r ".$1"; }
tmp=$(mktemp -d)
trap 'rm -rf "$tmp" "$hdr" "$body"' EXIT

# --- CRUD (o mesmo dos posts anteriores) --------------------------------------------------------
id=$(create "Teclado mecânico" "KEEP-$RUN" 199.90 10)
code=$(send PUT "/api/products/$id" "{\"name\":\"Teclado mecânico 2\",\"sku\":\"KEEP-$RUN\",\"price\":199.90,\"stock\":9,\"version\":0}")
[ "$code" = 200 ] || fail "PUT devolveu $code: $(cat "$body")"
jq -e '.version == 1 and .stock == 9' "$body" >/dev/null || fail "PUT inesperado: $(cat "$body")"
code=$(send PUT "/api/products/$id" "{\"name\":\"Teclado\",\"sku\":\"KEEP-$RUN\",\"price\":1,\"stock\":1,\"version\":0}")
[ "$code" = 409 ] || fail "PUT com versão velha devolveu $code"
problem 409 "Version conflict"
code=$(get "/api/products?size=1")
[ "$code" = 200 ] || fail "lista devolveu $code"
jq -e '.page.size == 1 and (.content | length) == 1' "$body" >/dev/null || fail "lista inesperada: $(cat "$body")"
code=$(send POST /api/products '{"name":"","sku":"X-1","price":1,"stock":1}')
[ "$code" = 400 ] || fail "POST inválido devolveu $code"
problem 400 "One or more validation errors occurred."
ok "CRUD: 201, 200 com version+1, 409, lista paginada, 400"

# --- Peça 1: em que thread a requisição roda ----------------------------------------------------
code=$(get /api/concurrency/threads)
[ "$code" = 200 ] || fail "threads devolveu $code"
jq -e '(.stack | type) == "string" and (.mode | IN("virtual", "platform", "async", "blocking"))
  and (.before.threadId | type) == "number" and (.after.threadId | type) == "number"
  and (.before.virtual | type) == "boolean"
  and .sameThread == (.before.threadId == .after.threadId)' "$body" >/dev/null || fail "threads inesperado: $(cat "$body")"
ok "threads ($(jq -c . "$body"))"

# --- Peça 2: a espera que prende (ou não) uma thread --------------------------------------------
code=$(get "/api/products/$id/availability")
[ "$code" = 200 ] || fail "availability devolveu $code: $(cat "$body")"
jq -e --arg id "$id" '. == {productId: $id, available: true, stock: 9}' "$body" >/dev/null || fail "availability inesperado: $(cat "$body")"
code=$(get "/api/products/000000000000000000000000/availability")
[ "$code" = 404 ] || fail "availability inexistente devolveu $code"
problem 404 "Product not found"
ok "availability -> 200 e 404"

# --- Peça 3: três fornecedores em paralelo -------------------------------------------------------
get "/api/products/$id/quote" >/dev/null   # aquece o caminho antes de medir
code=$(get "/api/products/$id/quote?mode=sequential")
[ "$code" = 200 ] || fail "quote sequential devolveu $code: $(cat "$body")"
jq -e '.mode == "sequential" and .complete == true' "$body" >/dev/null || fail "quote sequential inesperado: $(cat "$body")"
between elapsedMs 440 1500
seq_ms=$(jq -r .elapsedMs "$body")
code=$(get "/api/products/$id/quote")
[ "$code" = 200 ] || fail "quote devolveu $code: $(cat "$body")"
between elapsedMs 190 440
jq -e --arg id "$id" '.productId == $id and .mode == "parallel" and .complete == true
  and [.offers[].supplier] == ["alfa", "beta", "gama"] and all(.offers[]; .status == "OK")
  and [.offers[].price] == [199.90, 193.90, 185.91]
  and .bestOffer == {supplier: "gama", price: 185.91}' "$body" >/dev/null || fail "quote inesperado: $(cat "$body")"
grep -q '"price":199.90' "$body" || fail "escala do decimal perdida na oferta: $(cat "$body")"
ok "quote: sequencial ${seq_ms} ms, paralelo $(jq -r .elapsedMs "$body") ms, na ordem dos fornecedores"

code=$(get "/api/products/$id/quote?mode=turbo")
[ "$code" = 400 ] || fail "mode=turbo devolveu $code"
problem 400 "One or more validation errors occurred."
errors '{"mode":["mode must be one of: parallel, sequential"]}'
ok "mode inválido -> 400"

# --- Peça 4: o contexto (correlation id) chega às tarefas paralelas ------------------------------
curl -s -o "$body" -D "$hdr" -H "X-Correlation-Id: smoke-$RUN" "$BASE_URL/api/products/$id/quote"
jq -e --arg c "smoke-$RUN" 'all(.offers[]; .correlationId == $c)' "$body" >/dev/null \
  || fail "o correlation id não chegou às tarefas paralelas: $(cat "$body")"
ok "correlation id nas três tarefas"

# --- Peça 5: prazo e cancelamento ----------------------------------------------------------------
cancelled=$(counter cancelled)
code=$(get "/api/products/$id/quote?slow=true")
[ "$code" = 200 ] || fail "quote lento devolveu $code: $(cat "$body")"
between elapsedMs 490 1500
jq -e '.complete == false and [.offers[].status] == ["OK", "TIMEOUT", "OK"]
  and (.offers[1] | .supplier == "beta" and .price == null and .correlationId == null)
  and .bestOffer.supplier == "gama"' "$body" >/dev/null || fail "quote com prazo estourado inesperado: $(cat "$body")"
sleep 1   # a tarefa cancelada registra o contador na thread dela
[ "$(counter cancelled)" -gt "$cancelled" ] || fail "o fornecedor lento não foi cancelado (cancelled não aumentou)"
ok "prazo de 500 ms: resposta parcial em $(jq -r .elapsedMs "$body") ms e a tarefa lenta cancelada"

# --- Peça 6: no máximo 2 por vez, o resto ESPERA --------------------------------------------------
code=$(curl -s -o "$body" -D "$hdr" -w '%{http_code}' -X POST "$BASE_URL/api/products/$id/labels")
[ "$code" = 401 ] || fail "labels sem chave devolveu $code"
problem 401 "Unauthorized"
for i in 1 2 3 4 5 6; do
  curl -s -o "$tmp/label-$i" -w '%{http_code}\n' -X POST -H "X-Api-Key: $API_KEY" "$BASE_URL/api/products/$id/labels" > "$tmp/label-code-$i" &
done
wait
[ "$(cat "$tmp"/label-code-* | grep -c '^200$')" = 6 ] || fail "labels: esperado 6x 200, veio: $(cat "$tmp"/label-code-* | tr '\n' ' ')"
jq -s -e --arg s "KEEP-$RUN" 'length == 6 and all(.[]; .sku == $s and .concurrent >= 1 and .concurrent <= 2)
  and any(.[]; .concurrent == 2) and ([.[].waitedMs] | max) >= 350' "$tmp"/label-[1-6] >/dev/null \
  || fail "labels: limite de 2 não respeitado: $(cat "$tmp"/label-[1-6])"
ok "labels: 6 ao mesmo tempo, nunca mais de 2 imprimindo, todos atendidos"

# --- Peça 7: 2 rodando, 2 na fila, o resto recebe 503 ----------------------------------------------
for i in 1 2 3 4 5 6; do
  curl -s -o "$tmp/export-$i" -D "$tmp/export-hdr-$i" -w '%{http_code}\n' "$BASE_URL/api/products/export" > "$tmp/export-code-$i" &
done
wait
codes=$(cat "$tmp"/export-code-* | sort | tr '\n' ' ')
[ "$codes" = "200 200 200 200 503 503 " ] || fail "export: esperado 4x 200 e 2x 503, veio: $codes"
for i in 1 2 3 4 5 6; do
  if [ "$(cat "$tmp/export-code-$i")" = 503 ]; then
    cp "$tmp/export-$i" "$body"; cp "$tmp/export-hdr-$i" "$hdr"
    problem 503 "Too many concurrent requests"
    grep -qi '^retry-after: 1' "$hdr" || fail "503 sem Retry-After: 1"
  else
    jq -e '.totalProducts >= 1' "$tmp/export-$i" >/dev/null || fail "export inesperado: $(cat "$tmp/export-$i")"
  fi
done
code=$(get /api/products/export)
[ "$code" = 200 ] || fail "export depois da rajada devolveu $code (vaga não devolvida?)"
ok "export: 4x 200 (2 rodando + 2 na fila) e 2x 503 com Retry-After"

# --- Limpeza --------------------------------------------------------------------------------------
tmp_id=$(create "Mouse" "DEL-$RUN" 49.90 0)
code=$(get "/api/products/$tmp_id/availability")
jq -e '.available == false and .stock == 0' "$body" >/dev/null || fail "availability sem estoque inesperado: $(cat "$body")"
code=$(curl -s -o /dev/null -w '%{http_code}' -X DELETE -H "X-Api-Key: $API_KEY" "$BASE_URL/api/products/$tmp_id")
[ "$code" = 204 ] || fail "DELETE devolveu $code"
code=$(get "/api/products/$tmp_id")
[ "$code" = 404 ] || fail "GET após DELETE devolveu $code"
ok "DELETE -> 204, depois 404"

# --- Swagger --------------------------------------------------------------------------------------
code=$(get "/openapi/v1.json")
[ "$code" = 200 ] || fail "openapi devolveu $code"
jq -e '.paths["/api/products"] and .paths["/api/products/{id}/quote"] and .paths["/api/products/{id}/labels"]
  and .paths["/api/products/export"] and .paths["/api/concurrency/threads"]
  and .components.securitySchemes.ApiKey' "$body" >/dev/null || fail "openapi sem as rotas ou sem esquema ApiKey"
ok "openapi"
code=$(curl -s -L -o /dev/null -w '%{http_code}' "$BASE_URL/swagger")
[ "$code" = 200 ] || fail "swagger ui devolveu $code"
ok "swagger ui"

echo "🎉 smoke test OK em $BASE_URL"
