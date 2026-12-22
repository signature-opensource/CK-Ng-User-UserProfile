using CK.Core;
using CK.IO.User.PreferredCulture;
using CK.TypeScript;
using CK.TS.Angular;

namespace CK.Ng.UserProfile.PreferredCulture;

[NgPackage]
[Requires<UserProfilePackage>]
[RegisterTypeScriptType<ISetUserExtendedCultureCommand>]
public class UserProfilePreferredCulturePackage : TypeScriptPackage
{
}
