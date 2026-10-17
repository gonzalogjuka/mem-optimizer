namespace MemOptimizer.Core.Actions;

public static class Fixes
{
    public static ActionResult Apply(FixAction fix, bool dryRun) => fix switch
    {
        FixAction.PagefileSystemManaged => PagefileManager.SetSystemManaged(dryRun),
        FixAction.EnableCompression => CompressionManager.Set(enable: true, dryRun),
        FixAction.EnableSysMain => SysMainManager.Set(enable: true, dryRun),
        _ => new ActionResult(false, "Este hallazgo no tiene corrección automática."),
    };

    public static string Describe(FixAction fix) => fix switch
    {
        FixAction.PagefileSystemManaged => "Dejar el archivo de paginación administrado por Windows (con copia de seguridad; requiere reiniciar)",
        FixAction.EnableCompression => "Activar la compresión de memoria (requiere reiniciar)",
        FixAction.EnableSysMain => "Activar e iniciar el servicio SysMain",
        _ => "",
    };

    /// <summary>Equivalent CLI command, shown in reports so users can apply or script the fix.</summary>
    public static string Command(FixAction fix) => fix switch
    {
        FixAction.PagefileSystemManaged => "mem-optimizer pagefile auto",
        FixAction.EnableCompression => "mem-optimizer compression on",
        FixAction.EnableSysMain => "mem-optimizer sysmain on",
        _ => "",
    };
}
