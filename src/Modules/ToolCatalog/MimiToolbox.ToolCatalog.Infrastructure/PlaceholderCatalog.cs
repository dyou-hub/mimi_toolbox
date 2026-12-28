using MimiToolbox.ToolCatalog.Domain;
using MimiToolbox.ToolContracts;

namespace MimiToolbox.ToolCatalog.Infrastructure;

public static class PlaceholderCatalog
{
    public static IReadOnlyList<ToolDefinition> Create() =>
    [
        new(new ToolId("lan-control"), "局域网控制", "让局域网里的设备，从这里连接。发现设备、管理连接，构建你的本地控制中心。", ToolCategory.Network,
            ["设备互联", "远程管理"],
            [new("发现你的设备", "未来按授权范围发现局域网设备，显示真实的在线与离线状态。"),
             new("管理连接与会话", "未来支持设备配对与会话管理，具体控制能力由独立工具确定。"),
             new("集中的控制入口", "按实际能力接入控制面板，连接失败时给出明确原因。")], "内嵌页面 / 本地服务"),
        new(new ToolId("cooler-control"), "黑鲨散热器", "为你的散热设备留一个专属面板。连接设备、切换档位，按你的节奏保持冷静。", ToolCategory.Device,
            ["散热管理", "硬件设备"],
            [new("设备连接", "先验证型号、连接方式与协议，再实现设备连接。"),
             new("散热档位", "按真实设备能力提供档位，不假定全部型号支持。"),
             new("设备状态", "只展示能够实际读取的数据；未连接时显示清晰空态。")], "内嵌页面 / 外部应用"),
        new(new ToolId("environment"), "本地环境", "已经配好的环境，一眼就能找到。集中展示本地工具、版本与路径，少一点来回查找。", ToolCategory.Development,
            ["环境一览", "开发配置"],
            [new("集中查看环境", "优先复用已有环境工具的数据或程序入口。"),
             new("版本与路径", "展示实际检测到的版本和安装位置，不生成虚假数据。"),
             new("保留已有成果", "首版聚焦展示，不自动安装或修改系统环境。")], "优先接入现有程序")
    ];
}
