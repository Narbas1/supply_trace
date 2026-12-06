using System.Text;
using System.Text.Json;
using SupplyTrace.Infrastructure.ClickHouse;

namespace SupplyTrace.Api.Endpoints;

public static class AnalyticsCsv
{
    private static string Cell(string value)
    {
        var significant=value.AsSpan().TrimStart();
        var protect=(significant.Length>0 && "=+-@".Contains(significant[0])) ||
            (value.Length>0 && "\t\r\n".Contains(value[0]));
        return "\""+(protect?"'":"")+value.Replace("\"","\"\"")+"\"";
    }
    public static IResult Export(string report,JsonElement data,HttpContext context)
    {
        var columns=AnalyticsClient.Columns(report);
        var rows=data.GetProperty("items").EnumerateArray().ToArray();
        var csv=new StringBuilder();
        csv.AppendJoin(',',columns.Select(Cell)).Append("\r\n");
        foreach(var row in rows)
            csv.AppendJoin(',',columns.Select(name=>Cell(row.GetProperty(name).ToString()))).Append("\r\n");
        context.Response.Headers["X-Export-Limit"]=AnalyticsClient.ReportLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        context.Response.Headers["X-Export-Truncated"]=data.GetProperty("truncated").GetBoolean()?"true":"false";
        context.Response.Headers["X-Export-Row-Count"]=rows.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.File(Encoding.UTF8.GetBytes(csv.ToString()),"text/csv; charset=utf-8",report+".csv");
    }
}
