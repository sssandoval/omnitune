using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using OmniTune.Diagnostico;

namespace OmniTune
{
    // Painel de diagnóstico no navegador. Só neste PC, só com o endereço secreto e só leitura: não existe nenhum pedido que mude algo.
    public static class ServidorWeb
    {
        static HttpListener ouvinte;
        static string token = "";
        static int porta;
        static readonly object trava = new object(), travaRelatorio = new object();
        static Relatorio pronto; static DateTime quando;

        public static bool Ligado { get { return ouvinte != null; } }
        public static string Endereco { get { return "http://localhost:" + porta + "/" + token + "/"; } }

        public static void Ligar()
        {
            lock (trava)
            {
                if (ouvinte != null) return;
                var b = new byte[16]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
                token = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();   // um novo a cada vez
                var sorte = new Random();
                for (int n = 0; ; n++)
                {
                    porta = sorte.Next(49200, 60000);
                    var o = new HttpListener(); o.Prefixes.Add("http://localhost:" + porta + "/");
                    try { o.Start(); ouvinte = o; break; }
                    catch (HttpListenerException ex) { if (n >= 15) throw new Exception("Não foi possível abrir o painel neste PC. " + ex.Message); }   // porta ocupada: tenta outra
                }
                var este = ouvinte;
                new Thread(() => Ouvir(este)) { IsBackground = true }.Start();
                App.Log("Painel de diagnóstico ligado na porta " + porta);   // o endereço secreto não vai para o registro
            }
        }

        public static void Parar()
        {
            lock (trava) { if (ouvinte == null) return; var o = ouvinte; ouvinte = null; o.Close(); }
            lock (travaRelatorio) pronto = null;
            App.Log("Painel de diagnóstico desligado");
        }

        static void Ouvir(HttpListener o)
        {
            while (o.IsListening)
            {
                HttpListenerContext c;
                try { c = o.GetContext(); } catch { return; }   // desligado
                ThreadPool.QueueUserWorkItem(x =>
                {
                    try { Atender(c); }
                    catch (Exception ex) { if (o.IsListening) App.Log("Painel: " + ex.Message); try { c.Response.Abort(); } catch { } }
                });
            }
        }

        static void Atender(HttpListenerContext c)
        {
            var q = c.Request;
            // O Windows entrega pelo nome "localhost", que outro PC da rede poderia fingir: confere também de onde veio
            if (!IPAddress.IsLoopback(q.RemoteEndPoint.Address) || !IPAddress.IsLoopback(q.LocalEndPoint.Address)) { Responder(c, 403, "text/plain", "Acesso negado"); return; }
            var p = q.Url.AbsolutePath.Trim('/').Split('/');
            if (!Confere(p[0])) { Responder(c, 403, "text/plain", "Endereço inválido. Abra o painel pelo botão do OmniTune."); return; }
            if (q.HttpMethod != "GET") { Responder(c, 405, "text/plain", "Somente leitura"); return; }
            if (p.Length == 1) { Responder(c, 200, "text/html", Pagina()); return; }
            if (p.Length != 3 || p[1] != "api") { Responder(c, 404, "text/plain", "Não encontrado"); return; }
            object r = null;
            if (p[2] == "desempenho") r = Coletor.AoVivo();
            else if (p[2] == "relatorio") r = Relatorio(q.QueryString["novo"] == "1");
            else if (p[2] == "resumo")
            {
                var x = Relatorio(false);
                r = new Dictionary<string, object> { { "pc", x.pc }, { "gerado", x.gerado }, { "nota", x.nota }, { "frase", x.frase }, { "fazer", x.areas.SelectMany(a => a.itens).Where(i => i.fazer != "").OrderByDescending(i => i.pontos).ToList() } };
            }
            else r = Coletor.Uma(p[2]);
            if (r == null) Responder(c, 404, "text/plain", "Não encontrado"); else Responder(c, 200, "application/json", Coletor.Json(r));
        }

        // Compara todas as letras sempre, para o tempo de resposta não ajudar ninguém a adivinhar
        static bool Confere(string t)
        {
            if (t.Length != token.Length) return false;
            int d = 0; for (int i = 0; i < t.Length; i++) d |= t[i] ^ token[i];
            return d == 0;
        }

        static Relatorio Relatorio(bool novo)
        {
            lock (travaRelatorio)
            {
                // Vários cliques em Atualizar esperam a mesma leitura
                if (pronto == null || (novo && (DateTime.UtcNow - quando).TotalSeconds > 3)) { pronto = Coletor.Gerar("OmniTune " + App.Versao); quando = DateTime.UtcNow; }
                return pronto;
            }
        }

        public static string Pagina()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("web/index.html"))
            using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }

        static void Responder(HttpListenerContext c, int codigo, string tipo, string corpo)
        {
            var b = Encoding.UTF8.GetBytes(corpo); var r = c.Response;
            r.StatusCode = codigo; r.ContentType = tipo + "; charset=utf-8"; r.ContentLength64 = b.Length;
            r.Headers["Cache-Control"] = "no-store"; r.Headers["X-Content-Type-Options"] = "nosniff"; r.Headers["Referrer-Policy"] = "no-referrer"; r.Headers["X-Frame-Options"] = "DENY";
            r.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            r.OutputStream.Write(b, 0, b.Length); r.Close();
        }
    }

    public class PaginaDiagnostico
    {
        public readonly FrameworkElement Raiz;
        readonly TextBlock titulo, desc; readonly WrapPanel botoes;

        public PaginaDiagnostico(Area a)
        {
            StackPanel corpo;
            Raiz = Kit.Rolagem(out corpo);
            corpo.Children.Add(Kit.Cabecalho(a.Nome, a.Sub, a.Glifo, a.Cor));
            var c = Kit.Cartao(corpo);
            titulo = Kit.Add(c, Kit.Texto("", "Texto", 18, true));
            desc = Kit.Add(c, Kit.Texto("", "TextoSec", 12.5)); desc.Margin = new Thickness(0, 3, 0, 0);
            botoes = Kit.Linha(c, 14); botoes.Margin = new Thickness(0, 14, 0, -8);
            var v = Kit.Cartao(corpo, "O que ele confere");
            foreach (var t in new[] { "Windows, peças, espaço e saúde dos discos", "Telas azuis, desligamentos, erros de hardware e programas que travaram nos últimos 7 dias", "Drivers, antivírus, firewall, atualizações, rede, serviços e o que abre com o Windows" })
            { var x = Kit.Texto("• " + t, "Texto", 13); x.Margin = new Thickness(2, 3, 0, 3); v.Children.Add(x); }
            var p = Kit.Cartao(corpo, "Privacidade e outros PCs");
            foreach (var t in new[] { "O painel só funciona neste PC, com um endereço secreto que muda a cada vez. Ele apenas lê, não muda nada.", "O relatório exportado contém o nome do PC, o do usuário e os programas instalados. Confira antes de enviar a alguém.", "Para diagnosticar um PC sem o OmniTune, leve o arquivo coletor\\Diagnostico.cmd, que está na página do projeto no GitHub." })
            { var x = Kit.Texto(t, "TextoSec", 12.5); x.Margin = new Thickness(2, 3, 0, 5); p.Children.Add(x); }
            Montar();
        }

        void Montar()
        {
            bool on = ServidorWeb.Ligado;
            titulo.Text = on ? "O painel está ligado" : "Veja a saúde do PC no navegador";
            desc.Text = on ? "Fica disponível enquanto o OmniTune estiver aberto. Se fechou a aba, abra de novo." : "O OmniTune lê o estado do PC e mostra o que está bem, o que precisa de atenção e o que fazer.";
            botoes.Children.Clear();
            Kit.Botao(botoes, "Abrir diagnóstico no navegador", "\uE774", Abrir, "BtnDestaque");
            if (on) Kit.Botao(botoes, "Desligar o painel", "\uE711", () => { ServidorWeb.Parar(); Montar(); });
        }

        void Abrir()
        {
            try
            {
                ServidorWeb.Ligar();
                // Pelo Explorer, para o navegador abrir com permissão normal e não como administrador
                Process.Start(Path.Combine(Locais.Windows, "explorer.exe"), "\"" + ServidorWeb.Endereco + "\"").Dispose();
                Principal.Atual.Avisar("Painel aberto no navegador");
            }
            catch (Exception ex) { Dialogo.Aviso("Não foi possível abrir o painel", ex.Message); }
            Montar();
        }
    }
}
