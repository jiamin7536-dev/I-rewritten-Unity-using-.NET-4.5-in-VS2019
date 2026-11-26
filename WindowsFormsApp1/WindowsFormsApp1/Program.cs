using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WindowsFormsApp1
{
    static class Program
    {
        /// <summary>
        /// 应用程序的主入口点。
        /// </summary>
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 打包产物：exe 同目录存在 Game_Data\game.json 时直接运行游戏，不再进入编辑器
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string manifest = System.IO.Path.Combine(baseDir, "Game_Data", "game.json");
            if (System.IO.File.Exists(manifest))
            {
                try
                {
                    Application.Run(new PlayerForm(baseDir));
                }
                catch (Exception ex)
                {
                    MessageBox.Show("游戏启动失败：\n" + ex.Message, "Game", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return;
            }

            Application.Run(new HubForm());
        }
    }
}
