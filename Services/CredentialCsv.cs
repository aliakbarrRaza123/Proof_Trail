using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using ProofTrail.ViewModels;
namespace ProofTrail.Services;
public static class CredentialCsv
{
    public static readonly string[] Headers=["HolderEmail","Title","CredentialType","Program","Grade","IssueDate"];
    public static bool Dangerous(string? s) => s?.TrimStart() is {Length:>0} t && t[0] is '=' or '+' or '-' or '@';
    public static List<BulkError> ValidateRows(List<IssueCredentialInput> rows,DateTime today)
    {
        var errors=new List<BulkError>(); var seen=new HashSet<string>(StringComparer.Ordinal);
        for(var i=0;i<rows.Count;i++)
        {
            var row=rows[i]; var validation=new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            if(!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(row,new(row),validation,true))
                errors.AddRange(validation.Select(v=>new BulkError(i+2,v.ErrorMessage??"Invalid row")));
            if(row.IssueDate.Date>today.Date || row.IssueDate.Year<1900) errors.Add(new(i+2,"Issue date must be between 1900 and today."));
            if(new[]{row.HolderEmail,row.Title,row.CredentialType,row.Program,row.Grade}.Any(Dangerous)) errors.Add(new(i+2,"Formula-like cell is not allowed."));
            var identity=System.Text.Json.JsonSerializer.Serialize(new[]{row.HolderEmail.Trim().ToUpperInvariant(),row.Title.Trim(),row.CredentialType,row.Program?.Trim(),row.Grade?.Trim(),row.IssueDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)});
            if(!seen.Add(identity)) errors.Add(new(i+2,"Duplicate row."));
        }
        return errors;
    }
    public static (List<IssueCredentialInput> Rows,List<BulkError> Errors) Parse(Stream stream)
    {
        var rows=new List<IssueCredentialInput>(); var errors=new List<BulkError>();
        try
        {
            using var reader=new StreamReader(stream,new UTF8Encoding(true,true),false,1024,true);
            using var csv=new CsvReader(reader,new CsvConfiguration(CultureInfo.InvariantCulture){TrimOptions=TrimOptions.Trim,DetectColumnCountChanges=true});
            if(!csv.Read()) return (rows,[new(1,"CSV is empty.")]);
            csv.ReadHeader();
            if(!(csv.HeaderRecord??[]).SequenceEqual(Headers)) return (rows,[new(1,"Headers must match the downloaded template exactly.")]);
            while(csv.Read())
            {
                var line=csv.Parser.Row;
                if(rows.Count>=500) return (rows,[new(line,"Maximum 500 rows per import.")]);
                var cells=Headers.Select(h=>csv.GetField(h)??"").ToArray();
                if(cells.Any(Dangerous)) errors.Add(new(line,"Formula-like cells are not allowed."));
                if(!DateTime.TryParseExact(cells[5],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)) errors.Add(new(line,"IssueDate must use yyyy-MM-dd."));
                rows.Add(new(){HolderEmail=cells[0],Title=cells[1],CredentialType=cells[2],Program=cells[3],Grade=cells[4],IssueDate=date});
            }
            if(rows.Count==0) errors.Add(new(2,"Add at least one credential row."));
        }
        catch(DecoderFallbackException) { errors.Add(new(0,"Use a UTF-8 CSV file.")); }
        catch(CsvHelperException) { errors.Add(new(0,"Malformed CSV. Check quoting and column counts.")); }
        return(rows,errors);
    }
}
