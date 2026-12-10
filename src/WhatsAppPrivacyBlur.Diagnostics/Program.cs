using WhatsAppPrivacyBlur.Core;

// Ferramenta de linha de comando para as Etapas 1–2.
//   report                         diagnóstico somente leitura (padrão)
//   bridge-status   [--port N]     verifica listener e endpoints CDP
//   bridge-enable   [--port N] [--hive hkcu|hklm] [--yes]
//   bridge-disable  [--hive hkcu|hklm]
Console.OutputEncoding = System.Text.Encoding.UTF8;

var command = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "report";
var port = int.TryParse(Option("--port"), out var p) ? p : WebView2DebugBridge.DefaultPort;
RegHive? hive = Option("--hive")?.ToLowerInvariant() switch
{
    "hkcu" => RegHive.CurrentUser,
    "hklm" => RegHive.LocalMachine,
    null => null,
    var h => throw new ArgumentException($"--hive inválido: {h}"),
};

var registry = new WindowsRegistryAccess();
var backups = new RegistryBackupManager(registry, new JsonFileBackupStore(AppPaths.RegistryBackupFile));
var bridge = new WebView2DebugBridge(registry, backups);

try
{
    return command switch
    {
        "report" => Report(),
        "bridge-status" => await Status(),
        "bridge-enable" => Enable(),
        "bridge-disable" => Disable(),
        "cdp-probe" => await Probe(),
        "css-probe" => await CssProbe(),
        "dom-survey" => await DomSurvey(),
        "blur-test" => await BlurTest(),
        "store-screenshot" => await StoreScreenshot(),
        "page-check" => await PageCheck(reload: false),
        "page-reload" => await PageCheck(reload: true),
        _ => Usage(),
    };
}
catch (UnauthorizedAccessException ex)
{
    Console.Error.WriteLine($"Acesso negado ao Registro: {ex.Message}");
    Console.Error.WriteLine("Nada foi alterado. Pode ser necessário usar --hive hklm com elevação (UAC).");
    return 5;
}

int Report()
{
    Console.Write(EnvironmentReport.Collect(port).ToText());
    return 0;
}

async Task<int> Status()
{
    var det = ProcessMonitor.Detect();
    Console.WriteLine($"WhatsApp: {(det.Found ? "encontrado" : "não encontrado")}; WebView2 filhos: {det.WebView2Processes.Count}");
    Console.WriteLine($"Backups ativos do utilitário: {backups.Entries.Count}");
    foreach (var e in backups.Entries)
        Console.WriteLine($"  {e.Hive}\\{e.KeyPath} :: {e.ValueName} = {e.WrittenData} (existia antes: {e.ValueExisted})");

    var s = await BridgeStatus.CheckAsync(det, port);
    if (s.Listeners.Count == 0)
    {
        Console.WriteLine($"Porta {port}: nenhum listener (WhatsApp ainda não reiniciado com a depuração, ou política ignorada).");
        return 2;
    }
    foreach (var l in s.Listeners) Console.WriteLine($"Listener: {l.Address}:{l.Port} PID {l.OwnerPid}");
    Console.WriteLine($"Somente loopback: {s.AllLoopback}  |  Dono é WebView2 do WhatsApp: {s.OwnedByWhatsAppWebView}");
    if (!s.OwnedByWhatsAppWebView || !s.AllLoopback)
    {
        Console.WriteLine("Endpoint NÃO consultado: a porta não pertence ao WebView2 do WhatsApp ou não é loopback.");
        return 3;
    }
    if (s.Error is not null) { Console.WriteLine($"Erro ao consultar endpoint: {s.Error}"); return 4; }

    Console.WriteLine($"/json/version: {s.Version!.Browser} (protocolo {s.Version.ProtocolVersion})");
    Console.WriteLine($"/json/list: {s.Targets.Count} target(s)");
    foreach (var g in s.Targets.GroupBy(t => t.ToString()))
        Console.WriteLine($"  {g.Count()}x {g.Key}");
    Console.WriteLine($"Páginas WhatsApp (web.whatsapp.com): {s.WhatsAppPages.Count}; WebSocket em loopback: {s.WhatsAppPages.All(t => t.HasLoopbackWebSocket(port))}");
    return 0;
}

int Enable()
{
    var target = hive ?? RegHive.CurrentUser;
    var det = ProcessMonitor.Detect();
    if (!det.Found || det.HostExecutableNames.Count == 0)
    {
        Console.Error.WriteLine("WhatsApp Desktop não está em execução; abra-o para que o executável hospedeiro seja identificado.");
        return 2;
    }

    var listeners = PortProbe.GetListeners(port);
    var wvPids = det.WebView2Processes.Select(x => x.Pid).ToHashSet();
    if (listeners.Any(l => !wvPids.Contains(l.OwnerPid)))
    {
        Console.Error.WriteLine($"Porta {port} já está em uso por outro processo (PID {string.Join(", ", listeners.Select(l => l.OwnerPid))}). Escolha outra com --port.");
        return 3;
    }

    Console.WriteLine($"Alvo detectado: {string.Join(", ", det.HostExecutableNames)} (pacote {det.Package?.Name} {det.Package?.Version})");
    Console.WriteLine($"Será gravado em {target}\\{WebView2DebugBridge.PolicyKeyPath}:");
    foreach (var exe in det.HostExecutableNames)
        Console.WriteLine($"  {exe} = {WebView2DebugBridge.BuildArguments(port)}");
    Console.WriteLine();
    Console.WriteLine("AVISO DE SEGURANÇA: enquanto a porta de depuração estiver ativa, qualquer programa executado");
    Console.WriteLine("na sua conta do Windows poderá controlar o WebView2 do WhatsApp. O loopback impede acesso pela");
    Console.WriteLine("rede, mas não autentica programas locais.");

    if (!args.Contains("--yes"))
    {
        Console.Write("Confirmar? [s/N] ");
        if (!string.Equals(Console.ReadLine()?.Trim(), "s", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("Cancelado."); return 1; }
    }

    foreach (var c in bridge.Enable(target, det.HostExecutableNames, port))
        Console.WriteLine($"{c.Hive} {c.ExeName}: {c.Outcome}{(c.Detail is null ? "" : " — " + c.Detail)}");
    Console.WriteLine($"Backup em: {AppPaths.RegistryBackupFile}");
    Console.WriteLine("Reinicie o WhatsApp para que a configuração tenha efeito.");
    return 0;
}

int Disable()
{
    var results = bridge.Disable(hive);
    if (results.Count == 0) Console.WriteLine("Nenhuma entrada criada pelo utilitário foi encontrada.");
    foreach (var r in results)
    {
        Console.WriteLine($"{r.Entry.Hive} {r.Entry.ValueName}: {r.Outcome}");
        foreach (var k in r.RemovedKeys) Console.WriteLine($"  chave vazia removida: {k}");
    }
    Console.WriteLine("Reinicie o WhatsApp para encerrar um endpoint de depuração que já esteja aberto.");
    return results.Any(r => r.Outcome == RestoreOutcome.ModifiedExternally) ? 6 : 0;
}

// Etapa 3: conecta ao target do WhatsApp e avalia somente document.readyState.
async Task<int> Probe()
{
    var det = ProcessMonitor.Detect();
    var s = await BridgeStatus.CheckAsync(det, port);
    if (!s.EndpointUp)
    {
        Console.WriteLine($"Endpoint CDP indisponível (listeners: {s.Listeners.Count}, dono WhatsApp: {s.OwnedByWhatsAppWebView}, loopback: {s.AllLoopback}). {s.Error}");
        return 2;
    }
    var pages = s.WhatsAppPages.Where(t => t.HasLoopbackWebSocket(port)).ToList();
    if (pages.Count != 1)
    {
        Console.WriteLine($"Esperava 1 página web.whatsapp.com com WebSocket em loopback; encontrei {pages.Count}.");
        return 3;
    }

    var sw = System.Diagnostics.Stopwatch.StartNew();
    await using var client = await CdpClient.ConnectAsync(new Uri(pages[0].WebSocketDebuggerUrl!));
    Console.WriteLine($"Conectado ao target {pages[0]} em {sw.ElapsedMilliseconds} ms.");

    sw.Restart();
    var state = await client.EvaluateAsync("document.readyState");
    Console.WriteLine($"Runtime.evaluate(document.readyState) = \"{state.GetString()}\" em {sw.ElapsedMilliseconds} ms.");

    await client.DisposeAsync();
    Console.WriteLine($"Conexão encerrada; conectado = {client.IsConnected}.");
    return 0;
}

async Task<CdpClient?> ConnectToWhatsAppAsync()
{
    var s = await BridgeStatus.CheckAsync(ProcessMonitor.Detect(), port);
    var pages = s.WhatsAppPages.Where(t => t.HasLoopbackWebSocket(port)).ToList();
    if (!s.EndpointUp || pages.Count != 1)
    {
        Console.WriteLine($"Target do WhatsApp indisponível (endpoint: {s.EndpointUp}, páginas: {pages.Count}). {s.Error}");
        return null;
    }
    return await CdpClient.ConnectAsync(new Uri(pages[0].WebSocketDebuggerUrl!));
}

// Etapa 4: aplica uma moldura de prova, confirma após reload e remove.
async Task<int> CssProbe()
{
    var hold = int.TryParse(Option("--hold"), out var h) ? Math.Clamp(h, 0, 60) : 8;
    await using var client = await ConnectToWhatsAppAsync();
    if (client is null) return 2;
    var injector = new PrivacyStyleInjector(client);
    const string border = "getComputedStyle(document.documentElement, '::after').borderTopWidth";
    var ok = true;

    void Check(string what, bool pass) { ok &= pass; Console.WriteLine($"  [{(pass ? "OK" : "FALHA")}] {what}"); }

    Console.WriteLine("1) Aplicando estilo de prova (moldura magenta)...");
    await injector.ApplyAsync(PrivacyStyleInjector.ProbeCss);
    Check("<style> presente", await injector.IsAppliedAsync());
    Check("moldura com 4px", (await client.EvaluateAsync(border)).GetString() == "4px");

    Console.WriteLine("2) Reaplicando (idempotência)...");
    await injector.ApplyAsync(PrivacyStyleInjector.ProbeCss);
    Check("exatamente 1 <style> próprio",
        (await client.EvaluateAsync($"document.querySelectorAll('#{PrivacyStyleInjector.StyleId}').length")).GetInt32() == 1);

    Console.WriteLine("3) Recarregando a página do WhatsApp...");
    var sw = System.Diagnostics.Stopwatch.StartNew();
    await client.SendAsync("Page.reload", new System.Text.Json.Nodes.JsonObject { ["ignoreCache"] = false });
    var back = await WaitForAsync(async () =>
        (await client.EvaluateAsync("document.readyState")).GetString() == "complete" && await injector.IsAppliedAsync(),
        TimeSpan.FromSeconds(30));
    Check($"estilo reaplicado após reload ({sw.ElapsedMilliseconds} ms)", back);
    if (back) Check("moldura com 4px após reload", (await client.EvaluateAsync(border)).GetString() == "4px");

    if (hold > 0)
    {
        Console.WriteLine($"   (mantendo a moldura visível por {hold}s)");
        await Task.Delay(TimeSpan.FromSeconds(hold));
    }

    Console.WriteLine("4) Removendo...");
    await injector.RemoveAsync();
    Check("<style> removido", !await injector.IsAppliedAsync());
    Check("moldura ausente", (await client.EvaluateAsync(border)).GetString() != "4px");
    Check("script de novo documento cancelado", !injector.HasNewDocumentScript);

    Console.WriteLine(ok ? "Resultado: OK" : "Resultado: FALHA");
    return ok ? 0 : 1;
}

// Etapa 5 (ferramenta de desenvolvimento): levantamento estrutural sem texto. Ver tools/dom-survey/survey.js.
async Task<int> DomSurvey()
{
    var scriptPath = Option("--script") ?? Path.Combine(AppContext.BaseDirectory, "survey.js");
    var phase = Option("--phase") ?? "overview";
    var selectors = Option("--selectors") is { } sf ? File.ReadAllLines(sf).Where(l => l.Trim().Length > 0).ToArray() : [];
    await using var client = await ConnectToWhatsAppAsync();
    if (client is null) return 2;

    var prelude = $"globalThis.__survey_phase = {System.Text.Json.JsonSerializer.Serialize(phase)};" +
                  $"globalThis.__survey_selectors = {System.Text.Json.JsonSerializer.Serialize(selectors)};";
    try
    {
        var result = await client.EvaluateAsync(prelude + File.ReadAllText(scriptPath));
        Console.WriteLine(result.ValueKind == System.Text.Json.JsonValueKind.Undefined ? "null" : result.GetRawText());
    }
    finally
    {
        await client.EvaluateAsync("delete globalThis.__survey_phase; delete globalThis.__survey_selectors; true");
    }
    return 0;
}

// Etapa 5: aplica o blur real, valida contagens, toggles, hover localizado e LockAll; mantém para teste manual.
async Task<int> BlurTest()
{
    var hold = int.TryParse(Option("--hold"), out var h) ? Math.Clamp(h, 0, 600) : 60;
    var map = SelectorMap.LoadDefault();
    await using var client = await ConnectToWhatsAppAsync();
    if (client is null) return 2;
    var injector = new PrivacyStyleInjector(client);
    var ok = true;
    void Check(string what, bool pass) { ok &= pass; Console.WriteLine($"  [{(pass ? "OK" : "FALHA")}] {what}"); }

    async Task<IReadOnlyList<CategoryCount>> Counts()
    {
        await Task.Delay(400); // deixa a transição de 120 ms terminar
        return await SelectorDiagnostics.RunAsync(client, map);
    }

    async Task<string?> FilterOf(string selector, int index) =>
        (await client.EvaluateAsync($"(() => {{ const e = document.querySelectorAll({Js(selector)})[{index}]; return e ? getComputedStyle(e).filter : null; }})()")).GetString();

    // Índices de elementos inteiramente visíveis e no topo (não cobertos por outro painel) — para hover confiável.
    async Task<int[]> Visible(string selector) =>
        (await client.EvaluateAsync($"[...document.querySelectorAll({Js(selector)})].map((e, i) => {{ const r = e.getBoundingClientRect(); if (!(r.width > 0 && r.top >= 0 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth)) return -1; const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return hit && e.contains(hit) ? i : -1; }}).filter(i => i >= 0)"))
        .EnumerateArray().Select(x => x.GetInt32()).ToArray();

    async Task HoverOver(string selector, int index)
    {
        var c = await client.EvaluateAsync($"(() => {{ const r = document.querySelectorAll({Js(selector)})[{index}].getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; }})()");
        await MouseMove(c[0].GetDouble(), c[1].GetDouble());
    }

    async Task MouseMove(double x, double y)
    {
        await client.SendAsync("Input.dispatchMouseEvent", new System.Text.Json.Nodes.JsonObject { ["type"] = "mouseMoved", ["x"] = x, ["y"] = y });
        await Task.Delay(400);
    }

    try
    {
        Console.WriteLine("1) Aplicando blur com todas as categorias...");
        await injector.ApplyAsync(BlurCssBuilder.Build(map, new BlurOptions()));
        await MouseMove(1, 1);
        var all = await Counts();
        foreach (var c in all)
        {
            Console.WriteLine($"     {c.Category,-13} encontrados={c.Matched,3}  desfocados={c.Blurred,3}  seletores inválidos={c.InvalidSelectors}");
            Check($"{c.Category}: seletores válidos", c.InvalidSelectors == 0);
            if (c.Matched == 0) Console.WriteLine($"     AVISO: nenhum elemento de {c.Category} na tela agora (nada genérico é aplicado).");
            else Check($"{c.Category}: todos os encontrados desfocados", c.Blurred == c.Matched);
        }

        Console.WriteLine("2) Desligando uma categoria por vez...");
        foreach (var cat in Enum.GetValues<BlurCategory>())
        {
            var opts = cat switch
            {
                BlurCategory.Messages => new BlurOptions { Messages = false },
                BlurCategory.ChatPreviews => new BlurOptions { ChatPreviews = false },
                BlurCategory.ContactNames => new BlurOptions { ContactNames = false },
                BlurCategory.Images => new BlurOptions { Images = false },
                _ => new BlurOptions { Avatars = false },
            };
            await injector.ApplyAsync(BlurCssBuilder.Build(map, opts));
            var cs = await Counts();
            var self = cs.Single(x => x.Category == cat);
            var others = cs.Where(x => x.Category != cat).All(x => x.Blurred == x.Matched);
            Check($"sem {cat}: {cat} desfocados=0 e demais intactos", self.Blurred == 0 && others);
        }

        await injector.ApplyAsync(BlurCssBuilder.Build(map, new BlurOptions()));
        Console.WriteLine("3) Hover localizado (movimento do ponteiro via CDP, sem clique)...");
        const string msg = "#main [data-testid=\"msg-container\"]";
        // Linhas de conversa em qualquer lista (principal ou Arquivadas); cada uma tem exatamente 1 nome e 1 prévia.
        const string row = ":is([data-testid=\"cell-frame-container\"],[data-testid=\"message-yourself-row\"])";
        const string title = row + " [data-testid=\"cell-frame-title\"]";
        const string preview = row + " [data-testid=\"last-msg-status\"]";

        var vm = await Visible(msg);
        if (vm.Length >= 2)
        {
            await HoverOver(msg, vm[0]);
            Check("mensagem sob o cursor revelada", await FilterOf(msg, vm[0]) == "none");
            Check("outra mensagem continua desfocada", (await FilterOf(msg, vm[1]))?.Contains("blur") == true);
            await HoverOver(msg, vm[1]);
            Check("ao mover para outra, a anterior volta ao blur", (await FilterOf(msg, vm[0]))?.Contains("blur") == true);
        }
        else Console.WriteLine("     (menos de 2 mensagens visíveis; teste de hover de mensagens pulado)");

        var vr = await Visible(row);
        if (vr.Length >= 2)
        {
            await HoverOver(row, vr[0]);
            Check("linha sob o cursor: nome revelado", await FilterOf(title, vr[0]) == "none");
            Check("linha sob o cursor: prévia revelada", await FilterOf(preview, vr[0]) == "none");
            Check("outra linha: nome continua desfocado", (await FilterOf(title, vr[1]))?.Contains("blur") == true);
            Check("outra linha: prévia continua desfocada", (await FilterOf(preview, vr[1]))?.Contains("blur") == true);
        }

        Console.WriteLine("4) Bloqueio total (LockAll)...");
        await injector.ApplyAsync(BlurCssBuilder.Build(map, new BlurOptions { LockAll = true }));
        if (vm.Length >= 1)
        {
            await HoverOver(msg, vm[0]);
            Check("hover não revela a mensagem", (await FilterOf(msg, vm[0]))?.Contains("blur") == true);
        }
        if (vr.Length >= 1)
        {
            await HoverOver(row, vr[0]);
            Check("hover não revela o nome na lista", (await FilterOf(title, vr[0]))?.Contains("blur") == true);
        }
        await MouseMove(1, 1);

        await injector.ApplyAsync(BlurCssBuilder.Build(map, new BlurOptions()));
        if (hold > 0)
        {
            Console.WriteLine($"5) Blur ativo por {hold}s para teste manual (passe o mouse sobre mensagens e conversas)...");
            await Task.Delay(TimeSpan.FromSeconds(hold));
        }
    }
    finally
    {
        await injector.RemoveAsync();
        Console.WriteLine($"Blur removido ({(await injector.IsAppliedAsync() ? "FALHA: ainda presente" : "confirmado")}).");
    }

    Console.WriteLine(ok ? "Resultado: OK" : "Resultado: FALHA");
    return ok ? 0 : 1;
}

// Captura 1280x800 para a loja com desfoque forte + bloqueio total aplicados SÓ durante a captura,
// num <style> separado (não interfere no app de bandeja). Revise a imagem antes de publicar.
async Task<int> StoreScreenshot()
{
    var output = Option("--out") ?? Path.Combine("store", "screenshots", $"shot-{DateTime.Now:yyyyMMdd-HHmmss}.png");
    var px = int.TryParse(Option("--px"), out var v) ? Math.Clamp(v, 8, 30) : 14;
    await using var client = await ConnectToWhatsAppAsync();
    if (client is null) return 2;

    const string shotId = "wpb-store-shot";
    var css = BlurCssBuilder.Build(SelectorMap.LoadDefault(), new BlurOptions { LockAll = true, BlurPx = px });
    var install = $"(() => {{ let el = document.getElementById({Js(shotId)}); if (!el) {{ el = document.createElement('style'); el.id = {Js(shotId)}; (document.head || document.documentElement).appendChild(el); }} el.textContent = {Js(css)}; return true; }})()";
    var remove = $"(() => {{ document.getElementById({Js(shotId)})?.remove(); return true; }})()";
    try
    {
        await client.EvaluateAsync(install);
        await client.SendAsync("Input.dispatchMouseEvent", new System.Text.Json.Nodes.JsonObject { ["type"] = "mouseMoved", ["x"] = 1, ["y"] = 1 });
        await client.SendAsync("Emulation.setDeviceMetricsOverride", new System.Text.Json.Nodes.JsonObject
        {
            ["width"] = 1280, ["height"] = 800, ["deviceScaleFactor"] = 1, ["mobile"] = false,
        });
        await Task.Delay(1200);
        var shot = await client.SendAsync("Page.captureScreenshot", new System.Text.Json.Nodes.JsonObject { ["format"] = "png" }, TimeSpan.FromSeconds(20));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        await File.WriteAllBytesAsync(output, Convert.FromBase64String(shot.GetProperty("data").GetString()!));
        Console.WriteLine($"Captura salva: {Path.GetFullPath(output)} (blur {px}px, bloqueio total)");
    }
    finally
    {
        await client.SendAsync("Emulation.clearDeviceMetricsOverride");
        await client.EvaluateAsync(remove);
    }
    return 0;
}

// Verifica (sem alterar) se o estilo do app está na página; opcionalmente recarrega a página antes.
async Task<int> PageCheck(bool reload)
{
    await using var client = await ConnectToWhatsAppAsync();
    if (client is null) return 2;
    if (reload)
    {
        await client.SendAsync("Page.reload");
        Console.WriteLine("Página recarregada; aguardando...");
        await WaitForAsync(async () => (await client.EvaluateAsync("document.readyState")).GetString() == "complete", TimeSpan.FromSeconds(30));
        await Task.Delay(1500);
    }
    var present = (await client.EvaluateAsync(PrivacyStyleInjector.BuildIsAppliedScript())).ValueKind == System.Text.Json.JsonValueKind.True;
    Console.WriteLine($"Estilo do app presente: {present}");
    foreach (var c in await SelectorDiagnostics.RunAsync(client, SelectorMap.LoadDefault()))
        Console.WriteLine($"  {c.Category,-13} encontrados={c.Matched,3} desfocados={c.Blurred,3}");
    return present ? 0 : 1;
}

static string Js(string s) => System.Text.Json.JsonSerializer.Serialize(s);

static async Task<bool> WaitForAsync(Func<Task<bool>> condition, TimeSpan timeout)
{
    var deadline = DateTime.UtcNow + timeout;
    while (DateTime.UtcNow < deadline)
    {
        try { if (await condition()) return true; }
        catch (Exception ex) when (ex is CdpException or TimeoutException) { /* contexto em navegação */ }
        await Task.Delay(250);
    }
    return false;
}

int Usage()
{
    Console.WriteLine("Comandos: report | bridge-status | bridge-enable | bridge-disable | cdp-probe  [--port N] [--hive hkcu|hklm] [--yes]");
    return 64;
}

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
