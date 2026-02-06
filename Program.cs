using System;

namespace zxmapper
{
    internal static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            var application = new App();
            application.Run();
        }
    }
}
