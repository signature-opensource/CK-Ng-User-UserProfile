using CK.Core;
using CK.IO.UserProfile.Workspace;
using CK.TypeScript;
using CK.TS.Angular;

namespace CK.Ng.UserProfile.Workspace;

[NgPackage]
[Requires<UserProfilePackage>]
[RegisterTypeScriptType<ISetPreferredWorkspaceIdCommand>]
public class UserProfileWorkspacePackage : TypeScriptPackage
{
}
