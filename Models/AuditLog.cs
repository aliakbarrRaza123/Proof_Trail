namespace ProofTrail.Models;
public sealed class AuditLog
{
    public long Id {get;set;}
    public DateTime TimestampUtc {get;set;}
    public string? ActorUserId {get;set;}
    public string? ActorRole {get;set;}
    public string? ActorEmail {get;set;}
    public string Action {get;set;}="";
    public string EntityType {get;set;}="";
    public string? EntityId {get;set;}
    public int? InstitutionId {get;set;}
    public string? IpAddress {get;set;}
    public string Details {get;set;}="{}";
    public string Outcome {get;set;}="Success";
    public string PreviousHash {get;set;}=new('0',64);
    public string Hash {get;set;}="";
}
