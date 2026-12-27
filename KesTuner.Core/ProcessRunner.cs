using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace KesTuner
{
    public sealed class ProcessResult
    {
        public int ExitCode = -1;
        public string Output = "";
        public string Error = "";
        public bool TimedOut;
        public string StartError;
    }

    public static class ProcessRunner
    {
        // Аргументы процесса не логируются: в них могут быть пароли (rac --cluster-pwd)
        public static ProcessResult Run(string file, string args, int timeoutMs, Encoding encoding)
        {
            var res = new ProcessResult();
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = encoding,
                    StandardErrorEncoding = encoding,
                    WorkingDirectory = Path.GetTempPath()
                };
                using (var p = Process.Start(psi))
                {
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        res.TimedOut = true;
                        return res;
                    }
                    p.WaitForExit();
                    res.ExitCode = p.ExitCode;
                    res.Output = outTask.Result;
                    res.Error = errTask.Result;
                }
            }
            catch (Exception ex)
            {
                res.StartError = ex.Message;
            }
            return res;
        }
    }
}
