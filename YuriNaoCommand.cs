using System;
using CommandSystem;
using Exiled.API.Features;
using Exiled.Permissions.Extensions;

namespace ClassLibrary6
{
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    public class YuriNaoCommand : ICommand
    {
        public string Command => "yl";
        public string[] Aliases => new string[] { };
        public string Description => "设置玩家为友利奈绪";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            // 检查权限
            if (!sender.CheckPermission("yl.use"))
            {
                response = "你没有权限使用此命令";
                return false;
            }

            // 检查参数
            if (arguments.Count < 2)
            {
                response = "用法: yl set <玩家ID>";
                return false;
            }

            // 检查子命令
            if (arguments.At(0).ToLower() != "set")
            {
                response = "用法: yl set <玩家ID>";
                return false;
            }

            // 解析玩家ID
            if (!int.TryParse(arguments.At(1), out int playerId))
            {
                response = "无效的玩家ID";
                return false;
            }

            // 查找玩家
            Player target = Player.Get(playerId);
            if (target == null)
            {
                response = $"找不到ID为 {playerId} 的玩家";
                return false;
            }

            try
            {
                // 先处死玩家
                target.Kill("您的身份被管理员主动修改，这并不是自动刷新，若您认为涉及乱权请及时截屏举报");

                // 延迟1秒后分配角色
                MEC.Timing.CallDelayed(1f, () =>
                {
                    try
                    {
                        // 调用ExiledPlugin的分配方法
                        if (ExiledPlugin.Instance != null)
                        {
                            ExiledPlugin.Instance.AssignYuriNao(target);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"[友利奈绪命令] 分配角色失败: {ex.Message}");
                    }
                });

                response = $"已将 {target.Nickname} 设置为友利奈绪";
                return true;
            }
            catch (Exception ex)
            {
                response = $"执行命令失败: {ex.Message}";
                return false;
            }
        }
    }
}

