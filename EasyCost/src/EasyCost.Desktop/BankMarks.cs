using EasyCost.Domain;

namespace EasyCost.Desktop;

internal static class BankMarks
{
    internal static readonly Dictionary<string,string> Banks=new()
    {
        ["中国工商银行"]="工行|工商银行|ICBC",["中国建设银行"]="建行|建设银行|CCB",
        ["中国农业银行"]="农行|农业银行|ABC",["中国银行"]="中行|BOC",["交通银行"]="交行|BOCOM",
        ["招商银行"]="招行|CMB",["中信银行"]="中信|CITIC",["兴业银行"]="兴业|CIB",
        ["中国民生银行"]="民生|CMBC",["上海浦东发展银行"]="浦发|SPDB",["广发银行"]="广发|CGB",
        ["平安银行"]="平安",["华夏银行"]="华夏",["北京银行"]="北京银行",["上海银行"]="上海银行",
        ["浙商银行"]="浙商",["吉林银行"]="吉林银行",["大连银行"]="大连银行",["中国光大银行"]="光大|CEB"
    };
    internal static string For(Account a)
    {
        if(a.Type!="银行卡") return a.Type;
        foreach(var bank in Banks.Keys)
            if(a.Name.Contains(bank,StringComparison.Ordinal)) return bank;
        return Banks.SelectMany(b=>b.Value.Split('|').Select(alias=>(b.Key,alias)))
            .OrderByDescending(x=>x.alias.Length)
            .FirstOrDefault(x=>a.Name.Contains(x.alias,StringComparison.OrdinalIgnoreCase)).Key??a.Type;
    }
}
