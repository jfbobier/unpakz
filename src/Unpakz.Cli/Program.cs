using System;
using System.Globalization;
using System.Text;
using Unpakz.Interop;

namespace Unpakz.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);      // file names are Unicode; the default console code page is not
        Languages.Apply(Languages.Resolve(CultureInfo.CurrentUICulture));     // the Windows display language, or English
        return CliApp.Run(args, Console.Out, Console.Error);
    }
}
