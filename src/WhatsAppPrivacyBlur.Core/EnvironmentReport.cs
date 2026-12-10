using System.Text;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>
/// Relatório da Etapa 1. Contém somente dados técnicos (processos, versões, portas, Registro);
/// nunca conteúdo de conversas.
/// </summary>
public sealed class EnvironmentReport
{
    public required WhatsAppDetection WhatsApp { get; init; }
    public required string? WebView2RuntimeVersion { get; init; }
    public required int CdpPort { get; init; }
    public required IReadOnlyList<TcpListener> PortListeners { get; init; }
    public required IReadOnlyList<RegistryValueSnapshot> ExistingPolicies { get; init; }
    public required (string? User, string? Machine) GlobalEnvVar { get; init; }
    public required IReadOnlyList<ProcessInfo> AllProcesses { get; init; }

    public static EnvironmentReport Collect(int cdpPort = 9222)
    {
        var processes = ProcessMonitor.SnapshotProcesses();
        return new EnvironmentReport
        {
            AllProcesses = processes,
            WhatsApp = ProcessMonitor.Analyze(processes),
            WebView2RuntimeVersion = WebView2Environment.GetRuntimeVersion(),
            CdpPort = cdpPort,
            PortListeners = PortProbe.GetListeners(cdpPort),
            ExistingPolicies = WebView2Environment.ReadExistingPolicies(),
            GlobalEnvVar = WebView2Environment.ReadGlobalEnvVar(),
        };
    }

    public string ToText()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== WhatsApp Privacy Blur — diagnóstico do ambiente ===");
        sb.AppendLine($"Data: {DateTime.Now:yyyy-MM-dd HH:mm:ss}  |  SO: {Environment.OSVersion.VersionString}  |  .NET: {Environment.Version}");
        sb.AppendLine();

        sb.AppendLine("[WhatsApp Desktop (Microsoft Store)]");
        if (!WhatsApp.Found)
        {
            sb.AppendLine("  WhatsApp não encontrado (nenhum processo em execução dentro do pacote MSIX).");
        }
        else
        {
            if (WhatsApp.Package is { } pkg)
            {
                sb.AppendLine($"  Pacote:       {pkg.Name} {pkg.Version} ({pkg.Architecture})");
                sb.AppendLine($"  Família:      {pkg.FamilyName}");
                sb.AppendLine($"  Instalação:   {pkg.InstallDir}");
            }
            foreach (var p in WhatsApp.AppProcesses)
                sb.AppendLine($"  Processo app: {p.Name} (PID {p.Pid}, pai {p.ParentPid})");
            sb.AppendLine($"  Host(s) WebView2: {(WhatsApp.HostExecutableNames.Count == 0 ? "(nenhum)" : string.Join(", ", WhatsApp.HostExecutableNames))}");
            sb.AppendLine($"  Processos msedgewebview2 filhos: {WhatsApp.WebView2Processes.Count}");
            var wvPath = WhatsApp.WebView2Processes.Select(p => p.Path).FirstOrDefault(p => p is not null);
            if (wvPath is not null) sb.AppendLine($"  Runtime em uso: {wvPath}");
        }
        sb.AppendLine();

        sb.AppendLine("[WebView2 Runtime]");
        sb.AppendLine($"  Versão registrada: {WebView2RuntimeVersion ?? "(não encontrada)"}");
        sb.AppendLine();

        sb.AppendLine($"[Porta CDP {CdpPort}]");
        if (PortListeners.Count == 0)
        {
            sb.AppendLine("  Livre (nenhum listener).");
        }
        foreach (var l in PortListeners)
        {
            var owner = AllProcesses.FirstOrDefault(p => p.Pid == l.OwnerPid);
            var warn = l.IsLoopback ? "" : "  <-- ATENÇÃO: não é loopback";
            sb.AppendLine($"  Em uso: {l.Address}:{l.Port} por {owner?.Name ?? "?"} (PID {l.OwnerPid}){warn}");
        }
        sb.AppendLine();

        sb.AppendLine($"[Política {WebView2Environment.PolicyKeyPath}] (somente leitura)");
        if (ExistingPolicies.Count == 0) sb.AppendLine("  Nenhum valor em HKCU nem HKLM.");
        foreach (var v in ExistingPolicies)
        {
            var warn = v.Name == "*" ? "  <-- ATENÇÃO: curinga" : "";
            sb.AppendLine($"  {v.Hive}  {v.Name} [{v.Kind}] = {v.Data}{warn}");
        }
        sb.AppendLine();

        sb.AppendLine($"[Variável {WebView2Environment.EnvVarName}]");
        sb.AppendLine($"  Usuário: {GlobalEnvVar.User ?? "(não definida)"}");
        sb.AppendLine($"  Máquina: {GlobalEnvVar.Machine ?? "(não definida)"}");
        sb.AppendLine();

        var others = AllProcesses.Where(p => p.Name.Contains("PrivacyBlur", StringComparison.OrdinalIgnoreCase)
                                          && p.Pid != Environment.ProcessId).ToList();
        if (others.Count > 0)
        {
            sb.AppendLine("[Outras instâncias de utilitários de blur em execução]");
            foreach (var p in others) sb.AppendLine($"  {p.Name} (PID {p.Pid}) {p.Path}");
            sb.AppendLine();
        }

        sb.AppendLine("Nenhuma alteração foi feita no Registro ou no sistema.");
        return sb.ToString();
    }
}
