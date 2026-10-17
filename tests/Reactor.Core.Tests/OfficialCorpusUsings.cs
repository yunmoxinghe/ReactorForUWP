// ============================================================
// 官方 Yoga 测试语料的 using 补丁（**不动官方文件**）。
//
// 官方 tests/Reactor.Tests 工程开着 <c>ImplicitUsings</c>，本工程的无头面关着
// （它要保持"零 NuGet、显式依赖"这条性质，见 Reactor.Core.Tests.csproj 的注释）。
// 语料是直接 Compile Include 官方克隆的，不是拷进来的，所以缺的 using 只能由
// **本工程**补——写在官方文件里会变成"我们改过预言"，那这批绿就不值钱了。
//
// 只列编译器真报缺的三条（CS0103 Math / CS0246 List<>、InvalidOperationException 那一族）：
//   System                    —— Math、MathF、Exception 族
//   System.Collections.Generic —— List<>
//   System.Linq               —— 语料里的 Single/Empty 断言配套（真缺时编译器会说）
// ============================================================

global using System;
global using System.Collections.Generic;
