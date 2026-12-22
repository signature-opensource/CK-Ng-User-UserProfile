using CK.Core;
using CK.IO.User.NamedUser;
using CK.TypeScript;

namespace CK.Ng.UserProfile.NamedUser;

[TypeScriptPackage]
[Requires<UserProfilePackage>]
[RegisterTypeScriptType<ISetUserNamesCommand>]
public class UserProfileNamedUserPackage : TypeScriptPackage
{
}
