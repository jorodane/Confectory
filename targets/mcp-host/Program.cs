using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// A protocol adapter only. Domain tools execute in the existing, explicitly
// opened EditorHome capability. No project files, account store or shell here.
if(args.FirstOrDefault()=="--codex-catalogue")return await CodexSession.Catalogue(args);
if(args.FirstOrDefault() is "--codex-helper" or "--codex-home" or "--codex-saved")return await CodexSession.Run(args);
string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Confectory", "MCP", "instances");
if (args.Length == 2 && args[0] == "--instances") directory = Path.GetFullPath(args[1]);
else if (args.Length != 0) { Console.Error.WriteLine("Usage: Confectory.Mcp [--instances <private discovery directory>]"); return 2; }
var adapter = new Adapter(directory);
await adapter.Run();
return 0;

sealed class Adapter(string directory,bool embedded=false)
{
    const int MaxFrame = 8388608;
    long completedBytes;
    readonly object outputGate = new(), bindingGate = new();
    readonly string client = Guid.NewGuid().ToString("N");
    readonly ConcurrentDictionary<string, CancellationTokenSource> pending = new();
    readonly ConcurrentDictionary<string, (string Fingerprint, JsonObject Reply, string Engine)> completed = new();
    readonly SemaphoreSlim slots = new(2);
    readonly List<Task> workers = [];
    readonly CancellationTokenSource lifetime = new();
    JsonObject? binding;
    int selectionGeneration;
    string observedScope = "";
    volatile bool initialized, ready;
    static bool EngineTool(string name) => name is "engine_project_options" or "engine_project_propose" or "engine_project_status";
    static bool WorkspaceStageTool(string name) => name is "open_semantic_object_editor" or "workspace_request_build" or "workspace_request_pack" or "workspace_stage_media" or "workspace_helper" or "workspace_stage_assignment" or "workspace_request_proposal" or "workspace_stage" or "workspace_create" or
        "workspace_stage_declaration" or "workspace_stage_declaration_group" or "workspace_stage_view_layout" or "workspace_stage_view_target" or "workspace_stage_view" or "workspace_stage_object" or "workspace_stage_field" or
        "workspace_stage_membership" or "workspace_stage_button" or "workspace_stage_screen" or "workspace_stage_state" or "workspace_stage_binding" or "workspace_stage_widget" or "workspace_stage_panel" or "workspace_stage_method" or "workspace_stage_function" or "workspace_stage_relation" or "workspace_stage_group_removal";
    static bool WorkspaceTool(string name) => WorkspaceStageTool(name)||name is "workspace_list" or "workspace_read" or "workspace_inspect" or "workspace_changes";
    string EngineStamp(){lock(bindingGate)return selectionGeneration+":"+Text(binding,"instance");}

    static string Text(JsonNode? node, string key) => node?[key]?.GetValue<string>() ?? "";
    static JsonObject Error(int code, string message) => new() { ["code"] = code, ["message"] = message };
    void Write(JsonObject value)
    {
        lock (outputGate) { Console.Out.WriteLine(value.ToJsonString()); Console.Out.Flush(); }
    }
    void Changed() { if(!embedded)Write(new() { ["jsonrpc"] = "2.0", ["method"] = "notifications/tools/list_changed" }); }
    static JsonObject ToolResult(JsonNode? value, bool error = false) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = value?.ToJsonString() ?? "null" }), ["isError"] = error
    };
    static JsonObject Failure(string code) => ToolResult(new JsonObject { ["code"] = code, ["message"] = code switch
    {
        "context_contract_changed" => "허용된 함수나 공급자 또는 확정 리비전이 바뀌었습니다. Home에서 다시 선택해야 합니다.",
        "current_approved_context_required" => "workspace_changes(contextAction:true)의 단일 계약 또는 choices 목록에서 함수·공급자·서명·소유 객체·리비전과 approvedTargets를 확인하세요. 대상이 없으면 현 연결에서 소유자 Build가 필요합니다.",
        "pin_stale" => "연결 또는 확정 버전이 바뀌었습니다. workspace_list(wiring)으로 다시 찾아 주세요.",
        "pin_shape" => "같은 함수의 서로 다른 입력·출력 1~8개를 현재 버전으로 지정하세요. 구조 삽입과 연결은 한 묶음에 넣을 수 없습니다.",
        "pin_literal" => "이 포트는 해당 고정값을 받을 수 없습니다. 반복 횟수는 0~255, 배열 원소 읽기·교체의 인덱스는 0 이상이어야 합니다. int32·bool·string 이외에는 호환되는 입력이나 결과를 선택하세요.",
        "pin_producer" => "같은 실행 범위에서 먼저 계산되는 같은 타입의 결과만 가능합니다. options에서 셀과 출력 이름을 확인하세요.",
        "pin_contract" => "같은 실행 범위의 입력·변수·선언·배열 타입 및 선택한 객체와 필드 계약을 확인하세요. options의 pinValue를 그대로 사용하세요.",
        "pin_unchanged" => "이미 연결된 값입니다. 변경 묶음에서 제외하세요.",
        "pin_graph" => "현재 실행 경로·의존 관계 또는 전체 그래프 검증에서 거절됐습니다. 최신 확정본의 선택지를 다시 확인하세요.",
        "field_conflict" => "대상 필드 버전이 바뀌었습니다. 현재 값을 확인하세요.",
        "result_destination" => "허용된 직접 속성 또는 독립 상태의 Initial을 선택하세요.",
        "result_type" => "출력 이름과 대상 타입을 확인하세요.",
        "duplicate_destination" => "각 객체와 필드는 한 번만 선택하세요.",
        "unchanged_result" => "이미 같은 값인 대상은 제외하세요.",
        "result_contract" => "함수 계약, 실행 대상과 승인한 리비전을 확인하세요.",
        "result_unavailable" => "본인에게 허용된 완료 호출을 확인하세요. 자동으로 재실행하지 마세요.",
        "panel_locked" => "승인한 구성만 사용할 수 있습니다. 다른 구성에는 소유자의 새 연결이 필요합니다.",
        "panel_request_closed" => "이미 요청했거나 연결된 도구입니다. 기존 요청의 상태를 확인하세요.",
        "direct_view_unavailable" => "현재 Action과 연결할 직접 객체가 아닙니다. workspace_list(objectName)에서 읽을 수 있는 직접 객체를 고르고 현재 actionId를 확인하세요.",
        "workshop_source_unavailable" => "이번 연결에서 직접 등록한 공개 함수와 호환 편집창을 선택하세요. 이전 결과, 개인 보관본과 고정 참조는 공유할 수 없습니다.",
        "workshop_pending" => "작업실 도구 제안이 이미 있거나 대기 목록이 가득 찼습니다. 소유자의 검토를 기다리세요.",
        "workshop_unavailable" => "공유 범위, 객체 유형 또는 확정 버전이 바뀌었습니다. workspace_changes(example)의 workshop 목록을 다시 확인하세요.",
        "view_unavailable" => "현재 연결에서 사용할 수 없는 편집창입니다. workspace_changes(example)로 이 객체에 맞는 내 편집창을 다시 찾으세요.",
        "view_contract" => "workspace_changes(actionId, viewId, example)로 최신 호출 명세를 확인하고 inputs에는 직접 입력 항목만 넣으세요.",
        "view_changed_or_busy" => "편집창 또는 연결이 바뀌었거나 호출 진행 중입니다. 호출 종료 후 workspace_changes(actionId)에서 최신 viewId와 연결 버전을 확인하세요.",
        "binding_contract" => "변경할 입력 이름, $result, $caption만 한 번씩 지정하세요. 기존 필드와 같은 연결은 생략하세요.",
        "engine_not_running" => "Confectory의 AI 연결에서 Codex를 선택하고 엔진 연결을 준비하세요. 프로젝트는 나중에 선택할 수 있습니다.",
        "instance_not_found" => "연결할 엔진을 다시 조회하고 표시된 instanceId를 선택하세요.",
        "engine_unavailable" => "엔진이 닫혔거나 응답하지 않습니다. 앱의 연결 상태를 확인한 뒤 다시 연결하세요.",
        "no_engine_selected" => "confectory_instances로 준비된 엔진을 조회한 뒤 confectory_connect로 하나를 선택하세요.",
        "engine_changed" => "연결 대상 엔진이 바뀌었습니다. 엔진을 다시 조회하고 현재 엔진에서 새 요청으로 진행하세요.",
        "creation_pending" => "엔진 홈에 검토 대기 중인 생성 제안이 있습니다. 사용자가 검토하거나 거절한 뒤 새 제안을 만드세요.",
        "creation_budget" => "현재 엔진의 생성 제안 기록 한도에 도달했습니다. 엔진 연결을 닫고 새로 준비하세요.",
        "creation_proposal_missing" or "creation_proposal_retired" => "생성 제안이 없거나 종료되었습니다. 생성 상태를 확인하고 필요하면 새 제안을 요청하세요.",
        "invalid_creation_proposal" => "지원하는 템플릿과 이름·설명·명시적 생성 요청을 확인하세요. 저장 경로나 임의 타깃 팩은 제안할 수 없습니다.",
        "creation_owner_refused" => "현재 연결이 만든 생성 제안만 조회할 수 있습니다.",
        "read_only" => "읽기 전용 프로젝트 범위입니다. 앱에서 접근 범위를 해제한 뒤 편집 범위를 명시적으로 허용하세요. 엔진 연결은 유지됩니다.",
        "no_project_scope" => "엔진은 연결됐지만 프로젝트 접근 범위가 없습니다. 앱에서 대상을 선택하고 범위를 허용한 뒤 상태와 도구 목록을 갱신하세요.",
        "scope_changed" => "프로젝트 접근 범위가 바뀌었습니다. 엔진 연결을 유지한 채 상태와 도구 목록을 다시 확인하세요. 이전 요청은 재전송하지 않습니다.",
        "source_changed" => "선택한 노드 원본이나 계약이 바뀌었습니다. 앱에서 접근 범위를 해제하고 현재 원본으로 다시 허용하세요.",
        "cancelled" => "조회 대기를 취소했습니다.",
        "write_outcome_unknown" => "편집 결과를 확인하지 못했습니다. 자동 재전송하지 않습니다. 앱의 기존 변경 목록을 확인하세요.",
        "invalid_engine_response" => "엔진 응답을 검증할 수 없습니다. 앱의 연결을 다시 준비하세요.",
        _ => "현재 연결 범위에서 요청을 처리할 수 없습니다. 앱의 프로젝트·노드 선택과 변경 상태를 확인하세요."
    } }, true);

    public async Task Run()
    {
        using var input = Console.OpenStandardInput();var frames = new FrameReader(input);
        try
        {
            while (await frames.Read(lifetime.Token) is { } line)
            {
                JsonObject request;
                try { request = JsonNode.Parse(line)!.AsObject(); }
                catch { Write(new() { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = Error(-32700, "Parse error") }); continue; }
                if (Text(request, "jsonrpc") != "2.0" || request["method"] is not JsonValue methodValue || !methodValue.TryGetValue<string>(out string? method))
                { Write(new() { ["jsonrpc"] = "2.0", ["id"] = request["id"]?.DeepClone(), ["error"] = Error(-32600, "Invalid request") }); continue; }
                var parameters = request["params"] as JsonObject ?? new();
                if (request["id"] is null)
                {
                    if (method == "notifications/initialized" && initialized) ready = true;
                    if (method == "notifications/cancelled" && parameters["requestId"] is { } id && pending.TryGetValue(id.ToJsonString(), out var cancellation)) { try { cancellation.Cancel(); } catch (ObjectDisposedException) { } }
                    continue;
                }
                string requestKey = request["id"]!.ToJsonString();
                if (request["id"] is not JsonValue scalar || !(scalar.TryGetValue<string>(out _) || scalar.TryGetValue<long>(out _)) || requestKey.Length > 160)
                { Write(new() { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone(), ["error"] = Error(-32600, "Bounded scalar request ID required") }); continue; }
                string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(method + parameters.ToJsonString())));
                var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                if (pending.Count >= 8 || (!completed.ContainsKey(requestKey) && (completed.Count >= 256 || Interlocked.Read(ref completedBytes) >= 16777216)) || !pending.TryAdd(requestKey, cts))
                { cts.Dispose(); Write(new() { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone(), ["error"] = Error(-32000, "Request budget or duplicate pending ID") }); continue; }
                // Initialization stays ordered; tool calls may be cancelled while IPC waits.
                if (method == "initialize") await Complete(request, method, parameters, requestKey, fingerprint, cts);
                else workers.Add(Complete(request, method, parameters, requestKey, fingerprint, cts));
            }
        }
        catch (InvalidDataException) { Console.Error.WriteLine("MCP frame budget exceeded"); }
        finally { lifetime.Cancel(); await Task.WhenAll(workers);JsonObject? selected;lock(bindingGate)selected=binding;if(selected is not null)await Send(selected,"engine/forget",new(){["clientId"]=client},CancellationToken.None); }
    }

    async Task Complete(JsonObject request, string method, JsonObject parameters, string key, string fingerprint, CancellationTokenSource cts)
    {
        var reply = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone() };bool entered = false;string engine="";
        try
        {
            await slots.WaitAsync(cts.Token); entered = true;engine=EngineStamp();
            if (completed.TryGetValue(key, out var saved))
            {
                if (saved.Fingerprint != fingerprint) throw new ProtocolException(-32600, "Request ID reused with different input");
                string? scopeError = method=="tools/call"&&EngineTool(Text(parameters,"name"))&&saved.Engine!=EngineStamp()?"engine_changed":method == "tools/call" && Text(parameters, "name").StartsWith("workspace_", StringComparison.Ordinal) ? await CheckScope(parameters["arguments"] as JsonObject ?? new(), cts.Token) : null;
                reply = scopeError is null ? saved.Reply.DeepClone().AsObject() : new JsonObject { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone(), ["result"] = Failure(scopeError) };
            }
            else if (method == "initialize")
            {
                if (initialized) throw new ProtocolException(-32600, "Already initialized");
                string version = Text(parameters, "protocolVersion");
                if (version is not ("2025-11-25" or "2025-06-18" or "2025-03-26" or "2024-11-05")) version = "2025-06-18";
                initialized = true;
                reply["result"] = new JsonObject { ["protocolVersion"] = version, ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = true } }, ["serverInfo"] = new JsonObject { ["name"] = "confectory", ["version"] = "0.2.0" }, ["instructions"] = "Connect to an explicitly prepared engine before choosing a project. Connection grants no project access. Engine-level creation options and proposals work without a project; creation requires local review and folder selection, and never grants project access. After the user selects a project scope in Confectory, refresh status and tools; echo its exact projectId and scopeId. Existing drafts still require human Review/Confirm." };
            }
            else if (!ready) throw new ProtocolException(-32002, "Initialize the MCP session first");
            else if (method == "ping") reply["result"] = new JsonObject();
            else if (method == "tools/list") reply["result"] = new JsonObject { ["tools"] = await Tools(cts.Token) };
            else if (method == "tools/call") reply["result"] = await Call(Text(parameters, "name"), parameters["arguments"] as JsonObject ?? new(), key, cts.Token);
            else throw new ProtocolException(-32601, "Method not found");
        }
        catch (ProtocolException ex) { reply["error"] = Error(ex.Code, ex.Message); }
        catch (OperationCanceledException) { reply["result"] = Failure(method == "tools/call" && WorkspaceStageTool(Text(parameters, "name")) && !(Text(parameters,"name")=="workspace_helper"&&parameters["arguments"]?["operation"]?.ToString()=="wait") ? "write_outcome_unknown" : "cancelled"); }
        catch { reply["result"] = Failure("operation_refused"); }
        finally { if (entered) slots.Release(); pending.TryRemove(key, out _); cts.Dispose(); }
        int replyBytes = Encoding.UTF8.GetByteCount(reply.ToJsonString());
        if (replyBytes > MaxFrame) reply = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = request["id"]!.DeepClone(), ["result"] = Failure("result_budget") };
        if (!completed.ContainsKey(key))
        {
            // Keep the request ID reserved without replaying one-time pairing data,
            // user messages or old tool results after a Helper turn ends.
            bool ephemeral = method=="tools/call" && (Text(parameters,"name")=="workspace_helper" ||
                parameters["arguments"] is JsonObject arguments && arguments.ContainsKey("turn"));
            var cached = ephemeral ? new JsonObject { ["jsonrpc"]="2.0", ["id"]=request["id"]!.DeepClone(),
                ["result"]=Failure("operation_refused") } : reply;
            Interlocked.Add(ref completedBytes,Math.Min(replyBytes,MaxFrame));
            completed[key]=(fingerprint,cached,engine);
        }
        if (!lifetime.IsCancellationRequested) Write(reply);
    }
    static JsonObject Descriptor(string name, string description, JsonObject properties, params string[] required) => new()
    {
        ["name"] = name, ["description"] = description, ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = new JsonArray(required.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()), ["additionalProperties"] = false },
        ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["openWorldHint"] = false }
    };
    internal async Task<JsonArray> Tools(CancellationToken token)
    {
        var tools = new JsonArray(
            Descriptor("confectory_instances", "Find explicitly prepared local Confectory engines; never opens project files", new()),
            Descriptor("confectory_connect", "Select an engine by instanceId even without a project; grants no project access", new() { ["instanceId"] = new JsonObject { ["type"] = "string", ["maxLength"] = 32 } }, "instanceId"),
            Descriptor("confectory_status", "Read engine connection and separately authorized project scope; refresh tools after scope changes", new()),
            Descriptor("confectory_disconnect", "Forget this adapter's selection; does not close the engine or discard drafts", new()));
        JsonObject? selected;lock (bindingGate) selected = binding?.DeepClone().AsObject();
        if (selected is null) return tools;
        var response = await Send(selected, "tools/list", new(), token);
        if (response["ok"]?.GetValue<bool>() != true) return tools;
        if (response["result"] is not JsonArray definitions || definitions.Count > 29) throw new InvalidDataException();
        var names = definitions.Select(row => Text(row,"name")).ToHashSet(StringComparer.Ordinal);
        // Count only known optional extensions outside the original pack/media bound.
        // A new method or channel declaration must not hide every tool on a valid scope.
        int previous = definitions.Count - names.Count(name => name is "open_semantic_object_editor" or "workspace_request_build" or
            "workspace_stage_view" or "workspace_stage_view_layout" or "workspace_stage_view_target" or
            "workspace_stage_field" or "workspace_stage_method" or "workspace_helper" or "workspace_stage_assignment");
        if (names.Count != definitions.Count || previous > 20 ||
            previous == 20 && !names.Contains("workspace_request_pack") ||
            previous >= 19 && !names.Contains("workspace_stage_media")) throw new InvalidDataException();
        foreach (var row in definitions)
        {
            string name = Text(row, "name");if (!EngineTool(name)&&!WorkspaceTool(name) || row?["parameters"] is not JsonObject schema) throw new InvalidDataException();
            tools.Add(new JsonObject { ["name"] = name, ["description"] = Text(row, "description"), ["inputSchema"] = schema.DeepClone(), ["annotations"] = new JsonObject { ["readOnlyHint"] = !WorkspaceStageTool(name)&&name!="engine_project_propose", ["destructiveHint"] = false, ["openWorldHint"] = false } });
        }
        return tools;
    }
    void Observe(JsonObject status, int generation)
    {
        string scope = Text(status["scope"], "id") + ":" + (status["scopeVersion"]?.ToJsonString() ?? "");bool changed;
        lock (bindingGate) { if (generation != selectionGeneration) return;changed = scope != observedScope;observedScope = scope; }
        if (changed) Changed();
    }
    async Task<string?> CheckScope(JsonObject arguments, CancellationToken token)
    {
        JsonObject? selected;int generation;lock (bindingGate) { selected = binding?.DeepClone().AsObject();generation = selectionGeneration; }
        if (selected is null) return "no_engine_selected";
        var response = await Send(selected, "status", new(), token);
        lock (bindingGate) if (generation != selectionGeneration) return "scope_changed";
        if (response["ok"]?.GetValue<bool>() != true) return Text(response, "code");
        if (response["result"] is not JsonObject status) return "invalid_engine_response";Observe(status, generation);
        if (status["scope"] is not JsonObject scope) return "no_project_scope";
        return Text(scope, "id") == Text(arguments, "scopeId") && Text(scope, "projectId") == Text(arguments, "projectId") && Text(scope, "id").Length == 32 ? null : "scope_changed";
    }
    internal async Task<JsonObject> Call(string name, JsonObject arguments, string requestId, CancellationToken token)
    {
        if (name == "confectory_disconnect") {JsonObject? old;lock(bindingGate){old=binding;binding=null;selectionGeneration++;}if(old is not null)await Send(old,"engine/forget",new(){["clientId"]=client},token);Changed();return ToolResult(new JsonObject { ["connected"] = false }); }
        if (name == "confectory_instances")
        {
            var rows = new JsonArray();var unavailable = new JsonArray();foreach (var descriptor in Discover())
            {
                var response = await Send(descriptor, "status", new(), token);
                if (response["ok"]?.GetValue<bool>() == true && response["result"] is JsonObject status) { status["instanceId"] = descriptor["instance"]!.DeepClone();rows.Add(status.DeepClone()); }
                else unavailable.Add(new JsonObject { ["instanceId"] = descriptor["instance"]!.DeepClone(), ["code"] = Text(response, "code") });
            }
            return rows.Count == 0 ? Failure(unavailable.Count == 0 ? "engine_not_running" : "engine_unavailable") : ToolResult(new JsonObject { ["instances"] = rows, ["unavailable"] = unavailable, ["selectionRequired"] = rows.Count > 1 });
        }
        if (name == "confectory_connect")
        {
            string id = Text(arguments, "instanceId");var descriptor = Discover().SingleOrDefault(d => Text(d, "instance") == id);
            if (descriptor is null) return Failure("instance_not_found");
            int generation;JsonObject? old;lock (bindingGate) { old=binding;generation = ++selectionGeneration;binding = null; }
            if(old is not null)await Send(old,"engine/forget",new(){["clientId"]=client},token);
            var response = await Send(descriptor, "status", new(), token);if (response["ok"]?.GetValue<bool>() != true) return Failure(Text(response, "code"));
            lock (bindingGate) { if (generation != selectionGeneration) return Failure("scope_changed");binding = descriptor.DeepClone().AsObject();observedScope = ""; }Changed();return ToolResult(response["result"]);
        }
        JsonObject? selected;int selectedGeneration;lock (bindingGate) { selected = binding?.DeepClone().AsObject();selectedGeneration = selectionGeneration; }
        if (selected is null) return Failure("no_engine_selected");
        if (name == "confectory_status") { var status = await Send(selected, "status", new(), token);lock (bindingGate) if (selectedGeneration != selectionGeneration) return Failure("scope_changed");if (status["ok"]?.GetValue<bool>() == true && status["result"] is JsonObject observed) Observe(observed, selectedGeneration);return status["ok"]?.GetValue<bool>() == true ? ToolResult(status["result"]) : Failure(Text(status, "code")); }
        if(EngineTool(name)){
            var response=await Send(selected,"tools/call",new(){["name"]=name,["clientId"]=client,["callId"]=client+":"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestId))).ToLowerInvariant(),["arguments"]=arguments.DeepClone()},token);
            lock(bindingGate)if(selectedGeneration!=selectionGeneration)return Failure("engine_changed");
            return response["ok"]?.GetValue<bool>()==true?ToolResult(response["result"]):Failure(Text(response,"code"));
        }
        if (!WorkspaceTool(name)) return Failure("operation_refused");
        string? scopeError = await CheckScope(arguments, token);if (scopeError is not null) return Failure(scopeError);
        var result = await Send(selected, "tools/call", new() { ["name"] = name, ["callId"] = client + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestId))).ToLowerInvariant(), ["arguments"] = arguments.DeepClone() }, token);
        lock (bindingGate) if (selectedGeneration != selectionGeneration) return Failure(WorkspaceStageTool(name) ? "write_outcome_unknown" : "scope_changed");
        if (result["ok"]?.GetValue<bool>() == true) { scopeError = await CheckScope(arguments, token);return scopeError is null ? ToolResult(result["result"]) : Failure(WorkspaceStageTool(name) ? "write_outcome_unknown" : scopeError); }
        string code = Text(result, "code");return Failure(WorkspaceStageTool(name) && (code is "engine_unavailable" or "invalid_engine_response") ? "write_outcome_unknown" : code);
    }
    IEnumerable<JsonObject> Discover()
    {
        if (!Directory.Exists(directory) || new DirectoryInfo(directory).LinkTarget is not null) yield break;
        if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(directory) & (UnixFileMode)63) != 0) yield break;
        foreach (string file in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal).Take(8))
        {
            JsonObject? row = null;
            try
            {
                var info = new FileInfo(file);if (info.LinkTarget is not null || info.Length > 4096 || !Regex.IsMatch(Path.GetFileNameWithoutExtension(file), "^[a-f0-9]{32}$")) continue;
                row = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
                if (row["schema"]?.GetValue<int>() != 1 || Text(row, "instance") != Path.GetFileNameWithoutExtension(file)) row = null;
                else if (Text(row, "transport") == "named-pipe") { if (!OperatingSystem.IsWindows() || Text(row, "address") != "confectory-mcp-" + Text(row, "instance")) row = null; }
                else if (Text(row, "transport") == "unix")
                {
                    string owner = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))).ToLowerInvariant()[..16];
                    string expected = Path.Combine(Path.GetTempPath(), "confectory-mcp-" + owner, Text(row, "instance") + ".sock");if (Text(row, "address") != expected) row = null;
                }
                else row = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
            if (row is not null) yield return row;
        }
    }
    static async Task<JsonObject> Send(JsonObject instance, string operation, JsonObject payload, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);bool waiting=operation=="tools/call"&&Text(payload,"name")=="workspace_helper"&&Text(payload["arguments"],"operation")=="wait";
        timeout.CancelAfter(waiting?100000:operation=="status"?2000:12000);
        try
        {
            Stream stream;
            if (Text(instance, "transport") == "named-pipe") { var pipe = new NamedPipeClientStream(".", Text(instance, "address"), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);try { await pipe.ConnectAsync(timeout.Token);stream = pipe; } catch { pipe.Dispose();throw; } }
            else { var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);try { await socket.ConnectAsync(new UnixDomainSocketEndPoint(Text(instance, "address")), timeout.Token);stream = new NetworkStream(socket, true); } catch { socket.Dispose();throw; } }
            using (stream)
            {
                byte[] request = Encoding.UTF8.GetBytes(new JsonObject { ["instance"] = instance["instance"]!.DeepClone(), ["operation"] = operation, ["payload"] = payload }.ToJsonString() + "\n");if (request.Length > MaxFrame) throw new InvalidDataException();
                await stream.WriteAsync(request, timeout.Token);
                string? raw = await new FrameReader(stream).Read(timeout.Token);var result = JsonNode.Parse(raw ?? "") as JsonObject ?? throw new InvalidDataException();
                if (result["ok"] is not JsonValue ok || !ok.TryGetValue<bool>(out bool accepted) || accepted && !result.ContainsKey("result") || !accepted && result["code"] is not JsonValue) throw new InvalidDataException();
                return result;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException or DecoderFallbackException or InvalidOperationException or FormatException) { return new() { ["ok"] = false, ["code"] = "invalid_engine_response" }; }
        catch (Exception ex) when (ex is IOException or SocketException or TimeoutException or OperationCanceledException or UnauthorizedAccessException) { return new() { ["ok"] = false, ["code"] = "engine_unavailable" }; }
    }
    sealed class FrameReader(Stream input)
    {
        readonly byte[] buffer = new byte[8192];int at, count;
        public async Task<string?> Read(CancellationToken token)
        {
            using var bytes = new MemoryStream();
            while (true)
            {
                if (at == count) { count = await input.ReadAsync(buffer, token);at = 0;if (count == 0) return bytes.Length == 0 ? null : throw new InvalidDataException("Truncated frame"); }
                int newline = Array.IndexOf(buffer, (byte)10, at, count-at), end = newline < 0 ? count : newline;
                if (bytes.Length + end-at > MaxFrame) throw new InvalidDataException("Frame budget");
                bytes.Write(buffer, at, end-at);at = newline < 0 ? count : newline+1;
                if (newline >= 0) return new UTF8Encoding(false, true).GetString(bytes.ToArray());
            }
        }
    }
    sealed class ProtocolException(int code, string message) : Exception(message) { public int Code { get; } = code; }
}
