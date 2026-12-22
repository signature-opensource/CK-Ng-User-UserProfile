using CK.Core;
using CK.IO.User.NamedUser;
using CK.TypeScript;
using CK.TS.Angular;

namespace CK.Ng.UserProfile.NamedUser;

[NgPackage]
[Requires<UserProfilePackage>]
[RegisterTypeScriptType<ISetUserNamesCommand>]
public class UserProfileNamedUserPackage : TypeScriptPackage
{
}
