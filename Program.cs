using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace GravadorBorbaWhatsApp;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var mutex = new Mutex(
            true, "GravadorBorbaWhatsAppUnico", out bool primeiro);
        if (!primeiro) return;
        Application.Run(new Bandeja());
    }
}

internal sealed record InfoDispositivo(string Id, string Nome);

internal sealed record Detecao(
    InfoDispositivo? Saida, InfoDispositivo? Microfone)
{
    public bool EmChamada => Saida != null && Microfone != null;
}

internal sealed class Bandeja : ApplicationContext
{
    private readonly string pasta;
    private readonly string caminhoLog;
    private readonly NotifyIcon icone;
    private readonly ToolStripMenuItem itemStatus;
    private readonly ToolStripMenuItem itemManual;
    private readonly ToolStripMenuItem itemPausar;
    private readonly ToolStripMenuItem itemNavegador;
    private readonly ToolStripMenuItem itemInicioWindows;
    private readonly System.Windows.Forms.Timer relogio;
    private readonly Bitmap bitmapParado;
    private readonly Bitmap bitmapGravando;
    private readonly Icon iconeParado;
    private readonly Icon iconeGravando;
    private readonly Dictionary<string, DateTime> ultimosErros = new();
    private SynchronizationContext? contextoTela;
    private GravacaoAtual? gravacao;
    private bool gravacaoManual;
    private bool gravacaoConfirmada;
    private bool ignorarAteDesligar;
    private int confirmacoes;
    private int faltas;
    private string ultimoStatus = "";

    public Bandeja()
    {
        string documentos = Environment.GetFolderPath(
            Environment.SpecialFolder.MyDocuments);
        pasta = Path.Combine(documentos, "Gravador WhatsApp");
        string pastaAntiga = Path.Combine(
            documentos, "Gravador Borba WhatsApp");
        try
        {
            if (Directory.Exists(pastaAntiga) &&
                !Directory.Exists(pasta))
            {
                Directory.Move(pastaAntiga, pasta);
            }
        }
        catch
        {
            // Se nao migrar, comeca pasta nova e a antiga fica.
        }
        Directory.CreateDirectory(pasta);
        caminhoLog = Path.Combine(pasta, "log.txt");

        iconeParado = CriarIcone(Color.SeaGreen, out bitmapParado);
        iconeGravando = CriarIcone(Color.Red, out bitmapGravando);

        itemStatus = new ToolStripMenuItem("Vigiando o WhatsApp")
        {
            Enabled = false
        };
        itemManual = new ToolStripMenuItem("Gravar teste manual");
        itemManual.Click += (_, _) => AlternarManual();

        var itemPasta = new ToolStripMenuItem("Abrir pasta das gravações");
        itemPasta.Click += (_, _) => AbrirPasta();

        var itemDiagnostico = new ToolStripMenuItem(
            "Salvar diagnóstico de áudio");
        itemDiagnostico.Click += (_, _) => SalvarDiagnostico();

        itemPausar = new ToolStripMenuItem("Pausar automático")
        {
            CheckOnClick = true
        };
        itemNavegador = new ToolStripMenuItem(
            "Gravar WhatsApp no navegador (Edge/Chrome)")
        {
            CheckOnClick = true,
            Checked = LerOpcaoNavegador()
        };
        itemNavegador.CheckedChanged += (_, _) =>
            SalvarOpcaoNavegador(itemNavegador.Checked);
        itemInicioWindows = new ToolStripMenuItem(
            "Iniciar com o Windows")
        {
            CheckOnClick = true,
            Checked = EstaNoInicioDoWindows()
        };
        itemInicioWindows.CheckedChanged += (_, _) =>
            DefinirInicioDoWindows(itemInicioWindows.Checked);

        var itemSair = new ToolStripMenuItem("Sair");
        itemSair.Click += (_, _) => Sair();

        var menu = new ContextMenuStrip();
        menu.Items.Add(itemStatus);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(itemManual);
        menu.Items.Add(itemPasta);
        menu.Items.Add(itemDiagnostico);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(itemPausar);
        menu.Items.Add(itemNavegador);
        menu.Items.Add(itemInicioWindows);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(itemSair);

        icone = new NotifyIcon
        {
            Icon = iconeParado,
            Visible = true,
            Text = "Gravador WhatsApp: vigiando",
            ContextMenuStrip = menu
        };
        icone.DoubleClick += (_, _) => AbrirPasta();

        relogio = new System.Windows.Forms.Timer { Interval = 400 };
        relogio.Tick += (_, _) => Verificar();
        relogio.Start();
        Log("Gravador WhatsApp v0.1.5 iniciado");
    }

    private static Icon CriarIcone(Color cor, out Bitmap bitmap)
    {
        bitmap = new Bitmap(32, 32);
        using var desenho = Graphics.FromImage(bitmap);
        desenho.Clear(Color.Transparent);
        using var pincel = new SolidBrush(cor);
        desenho.FillEllipse(pincel, 4, 4, 24, 24);
        using var caneta = new Pen(Color.White, 3);
        desenho.DrawEllipse(caneta, 4, 4, 24, 24);
        return Icon.FromHandle(bitmap.GetHicon());
    }

    private void Verificar()
    {
        contextoTela ??= SynchronizationContext.Current;
        try
        {
            var deteccao = Detectar();
            if (ignorarAteDesligar && !deteccao.EmChamada)
            {
                ignorarAteDesligar = false;
            }

            if (gravacao == null)
            {
                if (itemPausar.Checked)
                {
                    DefinirStatus("Automático pausado", false);
                    confirmacoes = 0;
                    return;
                }
                if (deteccao.EmChamada && !ignorarAteDesligar)
                {
                    confirmacoes++;
                    DefinirStatus(
                        "Ligação do WhatsApp detectada, confirmando",
                        false);
                    if (confirmacoes >= 2)
                    {
                        IniciarGravacao(deteccao, false);
                    }
                }
                else
                {
                    confirmacoes = 0;
                    if (deteccao.Saida != null &&
                        deteccao.Microfone == null)
                    {
                        DefinirStatus(
                            "WhatsApp tocando, aguardando atender",
                            false);
                    }
                    else if (deteccao.Microfone != null &&
                             deteccao.Saida == null)
                    {
                        DefinirStatus(
                            "Microfone do WhatsApp ativo", false);
                    }
                    else
                    {
                        DefinirStatus("Vigiando o WhatsApp", false);
                    }
                }
            }
            else if (!gravacaoManual)
            {
                if (!gravacaoConfirmada && gravacao.Confirmada)
                {
                    gravacaoConfirmada = true;
                    DefinirStatus(
                        "Gravando ligação do WhatsApp", true);
                    Log("Ligação confirmada pela voz do outro lado");
                    icone.ShowBalloonTip(
                        2500,
                        "Gravador WhatsApp",
                        "Ligação do WhatsApp gravando",
                        ToolTipIcon.Info);
                }
                if (deteccao.EmChamada)
                {
                    faltas = 0;
                }
                else
                {
                    faltas++;
                    if (faltas >= 6)
                    {
                        PararGravacao("ligação encerrada");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogLimitado("verificar", ex.Message);
        }
    }

    private Detecao Detectar()
    {
        // No navegador quem usa microfone e saida e o processo
        // do Edge/Chrome, nao o do WhatsApp. So conta como
        // WhatsApp se houver janela do navegador com WhatsApp
        // no titulo.
        bool navegadorComWhats =
            itemNavegador.Checked && NavegadorComWhatsAberto();
        using var enumerador = new MMDeviceEnumerator();
        var saida = AcharSessaoWhats(
            enumerador, DataFlow.Render, navegadorComWhats);
        var microfone = AcharSessaoWhats(
            enumerador, DataFlow.Capture, navegadorComWhats);
        return new Detecao(saida, microfone);
    }

    private InfoDispositivo? AcharSessaoWhats(
        MMDeviceEnumerator enumerador, DataFlow fluxo,
        bool navegadorComWhats)
    {
        var aparelhos = enumerador.EnumerateAudioEndPoints(
            fluxo, DeviceState.Active);
        foreach (var aparelho in aparelhos)
        {
            try
            {
                var sessoes = aparelho.AudioSessionManager.Sessions;
                for (int i = 0; i < sessoes.Count; i++)
                {
                    var sessao = sessoes[i];
                    try
                    {
                        if (sessao.State ==
                                AudioSessionState.AudioSessionStateActive &&
                            EhWhats(sessao, navegadorComWhats))
                        {
                            return new InfoDispositivo(
                                aparelho.ID, aparelho.FriendlyName);
                        }
                    }
                    finally
                    {
                        sessao.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                LogLimitado(
                    "sessao-" + fluxo,
                    aparelho.FriendlyName + ": " + ex.Message);
            }
            finally
            {
                aparelho.Dispose();
            }
        }
        return null;
    }

    private static bool EhWhats(
        AudioSessionControl sessao, bool navegadorComWhats)
    {
        try
        {
            uint pid = sessao.GetProcessID;
            if (pid > 0)
            {
                string nome = NomeDoProcesso(pid);
                if (nome.StartsWith(
                        "WhatsApp", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (navegadorComWhats && EhNavegador(nome))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Tenta pelo nome da sessao abaixo.
        }
        try
        {
            return sessao.DisplayName.Contains(
                       "WhatsApp", StringComparison.OrdinalIgnoreCase) ||
                   sessao.IconPath.Contains(
                       "WhatsApp", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string NomeDoProcesso(uint pid)
    {
        try
        {
            using var processo = Process.GetProcessById((int)pid);
            return processo.ProcessName;
        }
        catch
        {
            return "";
        }
    }

    private static bool EhNavegador(string processo)
    {
        return processo.Equals("msedge",
                   StringComparison.OrdinalIgnoreCase) ||
               processo.Equals("chrome",
                   StringComparison.OrdinalIgnoreCase) ||
               processo.Equals("brave",
                   StringComparison.OrdinalIgnoreCase) ||
               processo.Equals("firefox",
                   StringComparison.OrdinalIgnoreCase) ||
               processo.Equals("opera",
                   StringComparison.OrdinalIgnoreCase);
    }

    private static bool NavegadorComWhatsAberto()
    {
        return JanelasDoNavegador(false).Count > 0;
    }

    private static List<string> JanelasDoNavegador(bool todas)
    {
        var janelas = new List<string>();
        EnumWindows((janela, _) =>
        {
            try
            {
                if (!IsWindowVisible(janela)) return true;
                string titulo = TituloDaJanela(janela);
                if (titulo.Length == 0) return true;
                if (!todas && !titulo.Contains(
                        "WhatsApp",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                GetWindowThreadProcessId(janela, out uint pid);
                string processo = NomeDoProcesso(pid);
                if (EhNavegador(processo))
                {
                    janelas.Add(processo + ": " + titulo);
                }
            }
            catch
            {
                // Janela que fechou no meio da varredura.
            }
            return true;
        }, IntPtr.Zero);
        return janelas;
    }

    private static string TituloDaJanela(IntPtr janela)
    {
        int tamanho = GetWindowTextLength(janela);
        if (tamanho <= 0) return "";
        var texto = new StringBuilder(tamanho + 1);
        GetWindowText(janela, texto, texto.Capacity);
        return texto.ToString();
    }

    private delegate bool EnumWindowsProc(
        IntPtr janela, IntPtr parametro);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(
        EnumWindowsProc callback, IntPtr parametro);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr janela);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(
        IntPtr janela, StringBuilder texto, int maximo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr janela);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(
        IntPtr janela, out uint pid);

    private void IniciarGravacao(Detecao deteccao, bool manual)
    {
        if (gravacao != null ||
            deteccao.Saida == null || deteccao.Microfone == null)
        {
            return;
        }
        try
        {
            var nova = new GravacaoAtual(
                pasta, deteccao.Saida, deteccao.Microfone,
                manual, Log);
            nova.Iniciar();
            gravacao = nova;
            gravacaoManual = manual;
            gravacaoConfirmada = manual;
            confirmacoes = 0;
            faltas = 0;
            itemManual.Text = "Parar gravação atual";
            DefinirStatus(
                manual
                    ? "Gravando teste manual"
                    : "Confirmando ligação",
                manual);
            Log("Gravação iniciada. Saída: " + deteccao.Saida.Nome +
                " | Microfone: " + deteccao.Microfone.Nome);
            if (manual)
            {
                icone.ShowBalloonTip(
                    2500,
                    "Gravador WhatsApp",
                    "Teste manual gravando",
                    ToolTipIcon.Info);
            }
        }
        catch (Exception ex)
        {
            gravacao = null;
            Log("Falha ao iniciar gravação: " + ex);
            icone.ShowBalloonTip(
                4000,
                "Gravador WhatsApp",
                "Não consegui gravar. Confere a permissão do " +
                "microfone para aplicativos de desktop.",
                ToolTipIcon.Warning);
        }
    }

    private void PararGravacao(string motivo)
    {
        var atual = gravacao;
        if (atual == null) return;
        gravacao = null;
        gravacaoManual = false;
        confirmacoes = 0;
        faltas = 0;
        itemManual.Text = "Gravar teste manual";
        DefinirStatus("Salvando gravação", false);
        Log("Parando gravação: " + motivo);
        Task.Run(() =>
        {
            string arquivo = "";
            try
            {
                arquivo = atual.PararEConverter();
            }
            catch (Exception ex)
            {
                Log("Falha ao salvar gravação: " + ex);
            }
            NaTela(() =>
            {
                if (arquivo.Length == 0)
                {
                    DefinirStatus(
                        "Gravação descartada", false);
                }
                else
                {
                    DefinirStatus("Vigiando o WhatsApp", false);
                    icone.ShowBalloonTip(
                        3000,
                        "Gravador WhatsApp",
                        "Salvo: " + Path.GetFileName(arquivo),
                        ToolTipIcon.Info);
                }
            });
        });
    }

    private void AlternarManual()
    {
        if (gravacao != null)
        {
            ignorarAteDesligar = true;
            PararGravacao("parada manual");
            return;
        }
        try
        {
            using var enumerador = new MMDeviceEnumerator();
            var saida = AparelhoPadrao(enumerador, DataFlow.Render);
            var microfone = AparelhoPadrao(
                enumerador, DataFlow.Capture);
            IniciarGravacao(new Detecao(saida, microfone), true);
        }
        catch (Exception ex)
        {
            Log("Falha no teste manual: " + ex);
            MessageBox.Show(
                "Não achei saída de som ou microfone padrão.\n\n" +
                ex.Message,
                "Gravador WhatsApp");
        }
    }

    private static InfoDispositivo AparelhoPadrao(
        MMDeviceEnumerator enumerador, DataFlow fluxo)
    {
        try
        {
            using var aparelho = enumerador.GetDefaultAudioEndpoint(
                fluxo, Role.Communications);
            return new InfoDispositivo(
                aparelho.ID, aparelho.FriendlyName);
        }
        catch
        {
            using var aparelho = enumerador.GetDefaultAudioEndpoint(
                fluxo, Role.Multimedia);
            return new InfoDispositivo(
                aparelho.ID, aparelho.FriendlyName);
        }
    }

    private void SalvarDiagnostico()
    {
        try
        {
            var texto = new StringBuilder();
            texto.AppendLine("Diagnóstico Gravador WhatsApp");
            texto.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            texto.AppendLine();
            texto.AppendLine("Janelas do navegador:");
            foreach (string janela in JanelasDoNavegador(true))
            {
                texto.AppendLine("  " + janela);
            }
            texto.AppendLine();
            using var enumerador = new MMDeviceEnumerator();
            foreach (var fluxo in new[]
                     { DataFlow.Render, DataFlow.Capture })
            {
                texto.AppendLine("== " + fluxo + " ==");
                var aparelhos = enumerador.EnumerateAudioEndPoints(
                    fluxo, DeviceState.Active);
                foreach (var aparelho in aparelhos)
                {
                    try
                    {
                        texto.AppendLine("Aparelho: " +
                                         aparelho.FriendlyName);
                        var sessoes =
                            aparelho.AudioSessionManager.Sessions;
                        for (int i = 0; i < sessoes.Count; i++)
                        {
                            var sessao = sessoes[i];
                            try
                            {
                                uint pid = 0;
                                try { pid = sessao.GetProcessID; }
                                catch { }
                                texto.AppendLine(
                                    "  pid=" + pid +
                                    " processo=" +
                                    NomeDoProcesso(pid) +
                                    " estado=" + sessao.State +
                                    " pico=" + Pico(sessao) +
                                    " nome=" + Seguro(
                                        () => sessao.DisplayName) +
                                    " icone=" + Seguro(
                                        () => sessao.IconPath));
                            }
                            finally
                            {
                                sessao.Dispose();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        texto.AppendLine("  erro: " + ex.Message);
                    }
                    finally
                    {
                        aparelho.Dispose();
                    }
                }
                texto.AppendLine();
            }
            string caminho = Path.Combine(pasta, "diagnostico.txt");
            File.WriteAllText(caminho, texto.ToString());
            Process.Start(new ProcessStartInfo(caminho)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log("Falha no diagnóstico: " + ex);
            MessageBox.Show(ex.Message, "Gravador WhatsApp");
        }
    }

    private static string Pico(AudioSessionControl sessao)
    {
        try
        {
            return sessao.AudioMeterInformation.MasterPeakValue
                .ToString("0.000");
        }
        catch
        {
            return "?";
        }
    }

    private static string Seguro(Func<string> ler)
    {
        try { return ler(); }
        catch { return ""; }
    }

    private void DefinirStatus(string texto, bool gravando)
    {
        if (texto == ultimoStatus) return;
        ultimoStatus = texto;
        itemStatus.Text = texto;
        icone.Icon = gravando ? iconeGravando : iconeParado;
        string dica = "Gravador WhatsApp: " + texto;
        icone.Text = dica.Length > 63 ? dica[..63] : dica;
    }

    private void AbrirPasta()
    {
        Directory.CreateDirectory(pasta);
        Process.Start(new ProcessStartInfo(
            "explorer.exe", "\"" + pasta + "\"")
        {
            UseShellExecute = true
        });
    }

    private static bool LerOpcaoNavegador()
    {
        try
        {
            using var chave = Registry.CurrentUser.OpenSubKey(
                @"Software\GravadorBorbaWhatsApp", false);
            object? valor = chave?.GetValue("GravarNavegador");
            return valor == null || Convert.ToInt32(valor) != 0;
        }
        catch
        {
            return true;
        }
    }

    private static void SalvarOpcaoNavegador(bool ligar)
    {
        try
        {
            using var chave = Registry.CurrentUser.CreateSubKey(
                @"Software\GravadorBorbaWhatsApp");
            chave.SetValue(
                "GravarNavegador", ligar ? 1 : 0,
                RegistryValueKind.DWord);
        }
        catch
        {
            // Sem salvar, volta ligado na proxima abertura.
        }
    }

    private bool EstaNoInicioDoWindows()
    {
        using var chave = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Run", false);
        return chave?.GetValue("GravadorWhatsApp") != null ||
               chave?.GetValue("GravadorBorbaWhatsApp") != null;
    }

    private void DefinirInicioDoWindows(bool ligar)
    {
        using var chave = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Run", true);
        if (chave == null) return;
        chave.DeleteValue("GravadorBorbaWhatsApp", false);
        if (ligar)
        {
            chave.SetValue(
                "GravadorWhatsApp",
                "\"" + Application.ExecutablePath + "\"");
        }
        else
        {
            chave.DeleteValue("GravadorWhatsApp", false);
        }
    }

    private void Sair()
    {
        relogio.Stop();
        var atual = gravacao;
        gravacao = null;
        if (atual != null)
        {
            try { atual.PararEConverter(); }
            catch (Exception ex) { Log("Erro ao sair: " + ex); }
        }
        icone.Visible = false;
        icone.Dispose();
        ExitThread();
    }

    private void NaTela(Action acao)
    {
        if (contextoTela != null)
        {
            contextoTela.Post(_ => acao(), null);
        }
        else
        {
            acao();
        }
    }

    private void Log(string mensagem)
    {
        try
        {
            lock (caminhoLog)
            {
                File.AppendAllText(
                    caminhoLog,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                    " " + mensagem + Environment.NewLine);
            }
        }
        catch
        {
            // Log nunca pode derrubar a gravacao.
        }
    }

    private void LogLimitado(string chave, string mensagem)
    {
        var agora = DateTime.Now;
        if (ultimosErros.TryGetValue(chave, out var ultimo) &&
            (agora - ultimo).TotalSeconds < 60)
        {
            return;
        }
        ultimosErros[chave] = agora;
        Log(chave + ": " + mensagem);
    }
}

internal sealed class GravacaoAtual
{
    private const int Taxa = 48000;
    private readonly string caminhoWav;
    private readonly string caminhoMp3;
    private readonly bool manterCurta;
    private readonly Action<string> log;
    private readonly MMDeviceEnumerator enumerador = new();
    private readonly MMDevice aparelhoSaida;
    private readonly MMDevice aparelhoMicrofone;
    private readonly FilaAudio filaRemoto = new();
    private readonly FilaAudio filaMicrofone = new();
    private readonly Stopwatch relogio = new();
    private WasapiLoopbackCapture? capturaSaida;
    private WasapiCapture? capturaMicrofone;
    private WaveFileWriter? escritor;
    private Thread? fioEscritor;
    private volatile bool parar;
    private float picoRemoto;
    private float picoMicrofone;
    private volatile int amostrasRemotoAudivel;

    // Ligacao de verdade tem voz do outro lado. Audio enviado
    // so tem a tua voz e a saida muda, entao nao confirma.
    public bool Confirmada => amostrasRemotoAudivel >= Taxa / 4;
    private long alvoFinal;
    private long quadrosEscritos;
    private string? arquivoFinal;

    public GravacaoAtual(
        string pasta,
        InfoDispositivo saida,
        InfoDispositivo microfone,
        bool manterCurta,
        Action<string> log)
    {
        this.manterCurta = manterCurta;
        this.log = log;
        string nome = "WhatsApp_" +
            DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        caminhoWav = Path.Combine(pasta, nome + ".wav");
        caminhoMp3 = Path.Combine(pasta, nome + ".mp3");
        aparelhoSaida = enumerador.GetDevice(saida.Id);
        aparelhoMicrofone = enumerador.GetDevice(microfone.Id);
    }

    public void Iniciar()
    {
        try
        {
            CriarCapturas(true);
            Comecar();
        }
        catch (Exception ex)
        {
            log("Formato 48 kHz recusado, usando o do aparelho: " +
                ex.Message);
            LimparCapturas();
            CriarCapturas(false);
            Comecar();
        }
    }

    private void CriarCapturas(bool forcarFormato)
    {
        var saida = new WasapiLoopbackCapture(aparelhoSaida);
        var microfone = new WasapiCapture(aparelhoMicrofone);
        if (forcarFormato)
        {
            // So a saida e forcada. O microfone fica no formato
            // nativo do aparelho: forcar outro formato faz alguns
            // drivers entregarem silencio sem dar erro.
            saida.WaveFormat = new WaveFormat(Taxa, 16, 2);
        }
        saida.DataAvailable += (_, e) => filaRemoto.Adicionar(
            e.Buffer, e.BytesRecorded, saida.WaveFormat);
        microfone.DataAvailable += (_, e) => filaMicrofone.Adicionar(
            e.Buffer, e.BytesRecorded, microfone.WaveFormat);
        capturaSaida = saida;
        capturaMicrofone = microfone;
        log("Formatos: saída " + saida.WaveFormat +
            " | microfone " + microfone.WaveFormat);
    }

    private void Comecar()
    {
        filaRemoto.Limpar();
        filaMicrofone.Limpar();
        capturaMicrofone!.StartRecording();
        capturaSaida!.StartRecording();
        escritor ??= new WaveFileWriter(
            caminhoWav, new WaveFormat(Taxa, 16, 1));
        relogio.Restart();
        if (fioEscritor == null)
        {
            fioEscritor = new Thread(Escrever)
            {
                IsBackground = true,
                Name = "gravador-borba-escritor"
            };
            fioEscritor.Start();
        }
    }

    private void Escrever()
    {
        var buffer = new float[Taxa / 10];
        while (!parar || quadrosEscritos < alvoFinal)
        {
            long alvo = parar
                ? alvoFinal
                : (long)(relogio.Elapsed.TotalSeconds * Taxa);
            if (quadrosEscritos >= alvo)
            {
                Thread.Sleep(10);
                continue;
            }
            int quantidade = (int)Math.Min(
                buffer.Length, alvo - quadrosEscritos);
            for (int i = 0; i < quantidade; i++)
            {
                float remoto = filaRemoto.Ler();
                float minha = filaMicrofone.Ler();
                if (Math.Abs(remoto) > picoRemoto)
                {
                    picoRemoto = Math.Abs(remoto);
                }
                if (Math.Abs(remoto) > 0.008f &&
                    amostrasRemotoAudivel < Taxa)
                {
                    amostrasRemotoAudivel++;
                }
                if (Math.Abs(minha) > picoMicrofone)
                {
                    picoMicrofone = Math.Abs(minha);
                }
                // Microfone cru costuma vir baixo, sem o ganho
                // automatico que o WhatsApp aplica. Tanh amplifica
                // sem estourar quando ja vem alto.
                float minhaAmplificada =
                    (float)Math.Tanh(minha * 2.0);
                buffer[i] = Math.Clamp(
                    remoto * 0.85f + minhaAmplificada * 0.85f,
                    -1f, 1f);
            }
            escritor!.WriteSamples(buffer, 0, quantidade);
            quadrosEscritos += quantidade;
        }
    }

    public string PararEConverter()
    {
        if (arquivoFinal != null) return arquivoFinal;
        try { capturaMicrofone?.StopRecording(); } catch { }
        try { capturaSaida?.StopRecording(); } catch { }
        Thread.Sleep(300);
        alvoFinal = (long)(relogio.Elapsed.TotalSeconds * Taxa);
        parar = true;
        fioEscritor?.Join(3000);
        try
        {
            escritor?.Flush();
            escritor?.Dispose();
        }
        catch { }
        escritor = null;
        LimparCapturas();
        log("Picos da gravação: outro lado " +
            picoRemoto.ToString("0.000") +
            " | microfone " + picoMicrofone.ToString("0.000") +
            " | outro lado audível " +
            (amostrasRemotoAudivel / (double)Taxa)
                .ToString("0.00") + "s");
        aparelhoSaida.Dispose();
        aparelhoMicrofone.Dispose();
        enumerador.Dispose();

        if (!manterCurta && !Confirmada)
        {
            try { File.Delete(caminhoWav); } catch { }
            log("Sem voz do outro lado, descartada. " +
                "Provável áudio enviado, não ligação.");
            arquivoFinal = "";
            return arquivoFinal;
        }

        if (!manterCurta && quadrosEscritos < Taxa * 3)
        {
            try { File.Delete(caminhoWav); } catch { }
            log("Gravação com menos de 3s descartada");
            arquivoFinal = "";
            return arquivoFinal;
        }

        try
        {
            MediaFoundationApi.Startup();
            using (var leitor = new WaveFileReader(caminhoWav))
            {
                MediaFoundationEncoder.EncodeToMp3(
                    leitor, caminhoMp3, 96000);
            }
            File.Delete(caminhoWav);
            log("Salvo " + caminhoMp3);
            arquivoFinal = caminhoMp3;
        }
        catch (Exception ex)
        {
            log("MP3 falhou, mantendo WAV: " + ex.Message);
            arquivoFinal = caminhoWav;
        }
        finally
        {
            try { MediaFoundationApi.Shutdown(); } catch { }
        }
        return arquivoFinal;
    }

    private void LimparCapturas()
    {
        try { capturaMicrofone?.StopRecording(); } catch { }
        try { capturaSaida?.StopRecording(); } catch { }
        try { capturaMicrofone?.Dispose(); } catch { }
        try { capturaSaida?.Dispose(); } catch { }
        capturaMicrofone = null;
        capturaSaida = null;
    }
}

internal sealed class FilaAudio
{
    private const int TaxaSaida = 48000;
    private readonly Queue<float> fila = new();
    private readonly object trava = new();
    private double fase;
    private float ultimo;

    public void Adicionar(byte[] buffer, int bytes, WaveFormat formato)
    {
        formato = formato.AsStandardWaveFormat();
        int canais = Math.Max(1, formato.Channels);
        int bytesPorAmostra = Math.Max(1, formato.BitsPerSample / 8);
        int bytesPorQuadro = canais * bytesPorAmostra;
        int quadros = bytes / bytesPorQuadro;
        if (quadros <= 0) return;

        var mono = new List<float>(quadros);
        for (int q = 0; q < quadros; q++)
        {
            float soma = 0;
            for (int c = 0; c < canais; c++)
            {
                int pos = q * bytesPorQuadro + c * bytesPorAmostra;
                soma += LerAmostra(buffer, pos, formato);
            }
            mono.Add(soma / canais);
        }

        List<float> saida;
        if (formato.SampleRate == TaxaSaida)
        {
            saida = mono;
            ultimo = mono[^1];
            fase = 0;
        }
        else
        {
            saida = new List<float>();
            double passo = (double)formato.SampleRate / TaxaSaida;
            double posicao = fase;
            while (posicao < mono.Count - 1)
            {
                int i = (int)Math.Floor(posicao);
                float fracao = (float)(posicao - i);
                float a = i < 0 ? ultimo : mono[i];
                float b = mono[i + 1];
                saida.Add(a + (b - a) * fracao);
                posicao += passo;
            }
            fase = posicao - mono.Count;
            ultimo = mono[^1];
        }

        lock (trava)
        {
            foreach (var amostra in saida)
            {
                fila.Enqueue(amostra);
            }
            while (fila.Count > TaxaSaida * 2)
            {
                fila.Dequeue();
            }
        }
    }

    private static float LerAmostra(
        byte[] buffer, int pos, WaveFormat formato)
    {
        if (formato.Encoding == WaveFormatEncoding.IeeeFloat &&
            formato.BitsPerSample == 32)
        {
            return BitConverter.ToSingle(buffer, pos);
        }
        if (formato.BitsPerSample == 16)
        {
            return BitConverter.ToInt16(buffer, pos) / 32768f;
        }
        if (formato.BitsPerSample == 24)
        {
            int valor = buffer[pos] |
                        (buffer[pos + 1] << 8) |
                        (buffer[pos + 2] << 16);
            if ((valor & 0x800000) != 0)
            {
                valor |= unchecked((int)0xFF000000);
            }
            return valor / 8388608f;
        }
        if (formato.BitsPerSample == 32)
        {
            return BitConverter.ToInt32(buffer, pos) / 2147483648f;
        }
        return 0;
    }

    public float Ler()
    {
        lock (trava)
        {
            return fila.TryDequeue(out float amostra) ? amostra : 0;
        }
    }

    public void Limpar()
    {
        lock (trava)
        {
            fila.Clear();
        }
        fase = 0;
        ultimo = 0;
    }
}
