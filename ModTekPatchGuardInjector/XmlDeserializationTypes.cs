using System.Xml.Serialization;

namespace ModTekPatchGuardInjector;

// XmlSerializer requires these classes to be public

[XmlRoot(ElementName = "ModTekPatchGuardInjector")]
public class PatchGuardConfig
{
    [XmlElement(ElementName = "GuardMember")]
    public GuardMember[] GuardMember = [];
}

public class GuardMember
{
    [XmlAttribute("InAssembly")]
    public string InAssembly;

    // Mono.Cecil type name, e.g. HBS.Data.DictionaryStore`1 or Namespace.Outer/Inner
    [XmlAttribute("ToType")]
    public string ToType;

    // Optional method name; when omitted, all methods with a body on ToType are guarded.
    [XmlAttribute("Name")]
    public string Name;

    [XmlAttribute("Comment")]
    public string Comment;

    public override string ToString()
    {
        var target = string.IsNullOrEmpty(Name) ? ToType : $"{ToType}.{Name}";
        return string.IsNullOrEmpty(Comment) ? target : $"{target} ({Comment})";
    }
}
