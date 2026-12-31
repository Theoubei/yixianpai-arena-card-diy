using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Xunit;

namespace ArenaCardDiy.Tests
{
    public sealed class NativeBattleContractTests
    {
        static ModuleDefinition Game()
        {
            var metadata = typeof(NativeBattleContractTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>();
            return ModuleDefinition.ReadModule(Assert.Single(metadata, m => m.Key == "ArenaHotUpdate").Value);
        }

        static string Root([CallerFilePath] string path = null)
        {
            return Path.GetDirectoryName(Path.GetDirectoryName(path));
        }

        static MethodDefinition Target(ModuleDefinition game, string type, string name, int arity)
        {
            var owner = game.GetType(type);
            Assert.NotNull(owner);
            Assert.False(owner.IsValueType, type);
            var method = Assert.Single(owner.Methods, m => m.Name == name && m.Parameters.Count == arity);
            Assert.True(method.HasBody && !method.HasGenericParameters, method.FullName);
            return method;
        }

        [Fact]
        public void AllDeclaredHooksHaveAnUnambiguousTarget()
        {
            using (var game = Game())
            using (var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "manifest.json"))))
            {
                var hooks = new HashSet<string>();
                foreach (var path in Directory.GetFiles(Path.Combine(Root(), "src", "Game"), "*.cs"))
                {
                    foreach (Match match in Regex.Matches(File.ReadAllText(path),
                        @"Try(?:Prefix|Postfix)\(""([\w.]+)"",\s*""(\w+)"",\s*(\d+)"))
                    {
                        string type = match.Groups[1].Value, method = match.Groups[2].Value;
                        Target(game, type, method, int.Parse(match.Groups[3].Value));
                        hooks.Add(type + "." + method);
                    }
                }
                Assert.NotEmpty(hooks);
                foreach (var item in manifest.RootElement.GetProperty("provides").GetProperty("hooks").EnumerateArray())
                    Assert.True(hooks.Remove(item.GetString()), item.GetString());
                Assert.Empty(hooks);
            }
        }

        [Fact]
        public void NativeExecutionContextAndBuffManagerAreAvailable()
        {
            using (var game = Game())
            {
                var context = game.GetType("CardExecutionContext");
                Assert.NotNull(context);
                Assert.False(context.IsValueType);
                Assert.Single(context.Methods, m => m.IsConstructor && !m.IsStatic && m.IsPublic && m.Parameters.Count == 0);
                Assert.Equal("BattleCharacter", Assert.Single(context.Fields, f => f.Name == "src").FieldType.FullName);
                Assert.Equal("BattleCharacter", Assert.Single(context.Fields, f => f.Name == "dst").FieldType.FullName);
                Assert.Equal("Proto.BattleCardInfo", Assert.Single(context.Fields, f => f.Name == "battleCardInfo").FieldType.FullName);
                foreach (string name in new[] { "CheckHouZhao", "CheckXingWei", "CheckAnima",
                    "CheckAdjacentEffectsBeforeCard", "CheckAdjacentEffectsAfterCard" })
                {
                    var method = Target(game, "CardActionBase", name, 1);
                    Assert.Equal(context.FullName, method.Parameters[0].ParameterType.FullName);
                    if (name == "CheckHouZhao" || name == "CheckXingWei")
                    {
                        Assert.True(method.IsStatic);
                        Assert.Equal("System.Boolean", method.ReturnType.FullName);
                    }
                }
                Assert.Equal("BattleBuffManager", Target(game, "BattleCharacter", "get_buffManager", 0).ReturnType.FullName);
                var enhancement = Target(game, "CardItem", "set_zhaoShiEnhancementId", 1);
                Assert.Equal("System.Int32", enhancement.Parameters[0].ParameterType.FullName);
                var set = Target(game, "BattleBuffManager", "SetValue", 2);
                Assert.Equal("BuffType", set.Parameters[0].ParameterType.Name);
                Assert.Equal("System.Int32", set.Parameters[1].ParameterType.FullName);

                var attack = Target(game, "BattleCharacter", "CalculateAttack", 3);
                Assert.Equal(context.FullName, attack.Parameters[0].ParameterType.FullName);
                Assert.Equal("BattleCharacter", attack.Parameters[1].ParameterType.FullName);
                Assert.Equal("System.Int32", attack.Parameters[2].ParameterType.FullName);
                var damage = Target(game, "BattleCharacter", "ApplyDamage", 3);
                Assert.Equal("BattleCharacter", damage.Parameters[0].ParameterType.FullName);
                Assert.Equal("DamageInfo", damage.Parameters[1].ParameterType.Name);
                Assert.Equal(context.FullName, damage.Parameters[2].ParameterType.FullName);
            }
        }
    }
}
