// Copyright (c) 2026 Jeff Dickson.
// SPDX-License-Identifier: MIT

using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharpSafeNumerics.Analyzers;

/// <summary>Provides automated Roslyn code fixes for strict numeric safety diagnostics.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StrictNumericCodeFixProvider)), Shared]
public sealed class StrictNumericCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        ImmutableArray.Create("SSN1001", "SSN1002", "SSN1003", "SSN1004", "SSN1005", "SSN1006", "SSN1008", "SSN1009", "SSN1011");

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
            return;

        foreach (var diagnostic in context.Diagnostics)
        {
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            switch (diagnostic.Id)
            {
                case "SSN1003":
                    RegisterIgnoredResultFix(context, diagnostic, node);
                    break;
                case "SSN1004":
                    RegisterThrowPolicyFix(context, diagnostic, node);
                    break;
                case "SSN1005":
                    RegisterRawPolicyConversionFix(context, diagnostic, node);
                    break;
                case "SSN1002":
                case "SSN1009":
                    RegisterArithmeticFix(context, diagnostic, node);
                    break;
                case "SSN1001":
                    RegisterNarrowingFix(context, diagnostic, node);
                    break;
                case "SSN1006":
                    RegisterValueReadFix(context, diagnostic, node);
                    break;
                case "SSN1008":
                    RegisterDefaultFix(context, diagnostic, node);
                    break;
                case "SSN1011":
                    RegisterUncheckedShiftFix(context, diagnostic, node);
                    break;
            }
        }
    }

    private static void RegisterIgnoredResultFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        var exprStmt = node.FirstAncestorOrSelf<ExpressionStatementSyntax>();
        if (exprStmt is null)
            return;

        ExpressionSyntax valueExpr = exprStmt.Expression is AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" } } discardAssign
            ? discardAssign.Right
            : exprStmt.Expression;

        var replacement = SyntaxFactory.ParseStatement(
            $"var result = {valueExpr.WithoutTrivia().ToFullString()};");

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Capture numeric result in local variable",
                createChangedDocument: ct => ReplaceStatementAsync(context.Document, exprStmt, replacement, ct),
                equivalenceKey: "SSN1003_CaptureResult"),
            diagnostic);
    }

    private static void RegisterRawPolicyConversionFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        var invocation = node.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (invocation is null ||
            invocation.ArgumentList.Arguments.Count != 1 ||
            invocation.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax declaration } } declarator })
        {
            return;
        }

        string? targetType = !declaration.Declaration.Type.IsVar
            ? declaration.Declaration.Type.WithoutTrivia().ToFullString()
            : invocation.Expression is MemberAccessExpressionSyntax ma
                ? ma.Expression.WithoutTrivia().ToFullString()
                : null;
        if (string.IsNullOrWhiteSpace(targetType))
            return;

        string operand = invocation.ArgumentList.Arguments[0].Expression.WithoutTrivia().ToFullString();
        string varName = declarator.Identifier.ValueText;
        var replacement = SyntaxFactory.ParseStatement(
            $"var {varName}Status = SafeInteger.TryConvert({operand}, out {targetType} {varName});");

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Use SafeInteger.TryConvert",
                createChangedDocument: ct => ReplaceStatementAsync(context.Document, declaration, replacement, ct),
                equivalenceKey: "SSN1005_SafeInteger.TryConvert"),
            diagnostic);
    }

    private static void RegisterUncheckedShiftFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        var binary = node.FirstAncestorOrSelf<BinaryExpressionSyntax>();
        if (binary is null ||
            binary.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax declaration } } declarator })
        {
            return;
        }

        string? helper = binary.Kind() switch
        {
            SyntaxKind.LeftShiftExpression => "SafeInteger.TryShiftLeft",
            SyntaxKind.RightShiftExpression => "SafeInteger.TryShiftRight",
            _ => null
        };
        if (helper is null)
            return;

        string targetType = declaration.Declaration.Type.IsVar ? "var" : declaration.Declaration.Type.WithoutTrivia().ToFullString();
        string varName = declarator.Identifier.ValueText;
        var replacement = SyntaxFactory.ParseStatement(
            $"var {varName}Status = {helper}({binary.Left.WithoutTrivia().ToFullString()}, {binary.Right.WithoutTrivia().ToFullString()}, out {targetType} {varName});");

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Use {helper}",
                createChangedDocument: ct => ReplaceStatementAsync(context.Document, declaration, replacement, ct),
                equivalenceKey: "SSN1011_" + helper),
            diagnostic);
    }

    private static void RegisterThrowPolicyFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        if (node is not ExpressionSyntax expression)
            return;

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Replace with ArithmeticPolicy.Reject",
                createChangedDocument: ct => ReplaceExpressionAsync(context.Document, expression,
                    SyntaxFactory.ParseExpression("ArithmeticPolicy.Reject"), ct),
                equivalenceKey: "SSN1004_ReplaceWithReject"),
            diagnostic);
    }

    private static void RegisterArithmeticFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        if (node is BinaryExpressionSyntax binary)
        {
            string? helper = binary.Kind() switch
            {
                SyntaxKind.AddExpression => "SafeInteger.Add",
                SyntaxKind.SubtractExpression => "SafeInteger.Subtract",
                SyntaxKind.MultiplyExpression => "SafeInteger.Multiply",
                SyntaxKind.DivideExpression => "SafeInteger.Divide",
                _ => null
            };
            if (helper is null)
                return;

            var replacement = SyntaxFactory.ParseExpression(
                $"{helper}({binary.Left.WithoutTrivia().ToFullString()}, {binary.Right.WithoutTrivia().ToFullString()})");

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Use {helper}",
                    createChangedDocument: ct => ReplaceExpressionAsync(context.Document, binary, replacement, ct),
                    equivalenceKey: diagnostic.Id + "_" + helper),
                diagnostic);
        }
        else if (node is AssignmentExpressionSyntax compound && compound.Parent is ExpressionStatementSyntax stmt)
        {
            string? helper = compound.Kind() switch
            {
                SyntaxKind.AddAssignmentExpression => "SafeInteger.Add",
                SyntaxKind.SubtractAssignmentExpression => "SafeInteger.Subtract",
                SyntaxKind.MultiplyAssignmentExpression => "SafeInteger.Multiply",
                SyntaxKind.DivideAssignmentExpression => "SafeInteger.Divide",
                _ => null
            };
            if (helper is null)
                return;

            string lhs = compound.Left.WithoutTrivia().ToFullString();
            string rhs = compound.Right.WithoutTrivia().ToFullString();
            var replacement = SyntaxFactory.ParseStatement(
                $"var {lhs}Result = {helper}({lhs}, {rhs});");

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Use {helper}",
                    createChangedDocument: ct => ReplaceStatementAsync(context.Document, stmt, replacement, ct),
                    equivalenceKey: diagnostic.Id + "_Compound_" + helper),
                diagnostic);
        }
        else if (node is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } unary)
        {
            var replacement = SyntaxFactory.ParseExpression(
                $"SafeInteger.Negate({unary.Operand.WithoutTrivia().ToFullString()})");

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: "Use SafeInteger.Negate",
                    createChangedDocument: ct => ReplaceExpressionAsync(context.Document, unary, replacement, ct),
                    equivalenceKey: diagnostic.Id + "_SafeInteger.Negate"),
                diagnostic);
        }
    }

    private static void RegisterNarrowingFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        var cast = node.FirstAncestorOrSelf<CastExpressionSyntax>();
        if (cast is null ||
            cast.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax declaration } } declarator })
        {
            return;
        }

        string targetType = cast.Type.WithoutTrivia().ToFullString();
        string operand = cast.Expression.WithoutTrivia().ToFullString();
        string varName = declarator.Identifier.ValueText;
        var replacement = SyntaxFactory.ParseStatement(
            $"var {varName}Status = SafeInteger.TryConvert({operand}, out {targetType} {varName});");

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Use SafeInteger.TryConvert",
                createChangedDocument: ct => ReplaceStatementAsync(context.Document, declaration, replacement, ct),
                equivalenceKey: "SSN1001_SafeInteger.TryConvert"),
            diagnostic);
    }

    private static void RegisterValueReadFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        var member = node.FirstAncestorOrSelf<MemberAccessExpressionSyntax>();
        if (member is null ||
            member.Name.Identifier.ValueText is not ("Value" or "RawValue" or "Numerator" or "Denominator") ||
            member.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax declaration } } declarator })
        {
            return;
        }

        string receiver = member.Expression.WithoutTrivia().ToFullString();
        string varName = declarator.Identifier.ValueText;
        string outType = declaration.Declaration.Type.IsVar ? "var" : declaration.Declaration.Type.WithoutTrivia().ToFullString();
        string propName = member.Name.Identifier.ValueText;

        if (propName is "Numerator" or "Denominator")
        {
            string args = propName == "Numerator"
                ? $"out {outType} {varName}, out _"
                : $"out _, out {outType} {varName}";
            var rationalReplacement = SyntaxFactory.ParseStatement(
                $"bool {varName}Ok = {receiver}.TryGetComponents({args});");

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: "Use TryGetComponents",
                    createChangedDocument: ct => ReplaceStatementAsync(context.Document, declaration, rationalReplacement, ct),
                    equivalenceKey: "SSN1006_TryGetComponents"),
                diagnostic);
            return;
        }

        string tryMethod = propName == "RawValue" ? "TryGetRawValue" : "TryGetValue";
        var replacement = SyntaxFactory.ParseStatement(
            $"bool {varName}Ok = {receiver}.{tryMethod}(out {outType} {varName});");

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Use {tryMethod}",
                createChangedDocument: ct => ReplaceStatementAsync(context.Document, declaration, replacement, ct),
                equivalenceKey: "SSN1006_" + tryMethod),
            diagnostic);
    }

    private static void RegisterDefaultFix(CodeFixContext context, Diagnostic diagnostic, SyntaxNode node)
    {
        var expr = node.FirstAncestorOrSelf<ExpressionSyntax>();
        if (expr is null)
            return;

        LocalDeclarationStatementSyntax? declaration = null;
        VariableDeclaratorSyntax? declarator = null;
        if (expr.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax decl } } v })
        {
            declaration = decl;
            declarator = v;
        }

        string? typeName = expr switch
        {
            DefaultExpressionSyntax def => def.Type.WithoutTrivia().ToFullString(),
            ObjectCreationExpressionSyntax obj => obj.Type.WithoutTrivia().ToFullString(),
            _ when declaration is not null && !declaration.Declaration.Type.IsVar => declaration.Declaration.Type.WithoutTrivia().ToFullString(),
            _ => null
        };
        if (typeName is null)
            return;

        if (IsRationalTypeName(typeName))
        {
            var zeroExpr = SyntaxFactory.ParseExpression($"{typeName}.Zero");
            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Initialize with {typeName}.Zero",
                    createChangedDocument: ct => ReplaceExpressionAsync(context.Document, expr, zeroExpr, ct),
                    equivalenceKey: "SSN1008_RationalZero"),
                diagnostic);
            return;
        }

        if (declaration is null || declarator is null)
            return;

        string varName = declarator.Identifier.ValueText;
        var replacement = SyntaxFactory.ParseStatement(
            $"var {varName}Status = {typeName}.TryCreate({typeName}.Minimum, out {typeName} {varName});");

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Initialize with {typeName}.TryCreate",
                createChangedDocument: ct => ReplaceStatementAsync(context.Document, declaration, replacement, ct),
                equivalenceKey: "SSN1008_TryCreate"),
            diagnostic);
    }

    private static bool IsRationalTypeName(string typeName)
    {
        int lastDot = typeName.LastIndexOf('.');
        string simple = lastDot >= 0 ? typeName.Substring(lastDot + 1) : typeName;
        return simple is "Rational64" or "Rational128" || simple.StartsWith("Rational<", System.StringComparison.Ordinal);
    }

    private static async Task<Document> ReplaceExpressionAsync(
        Document document, ExpressionSyntax original, ExpressionSyntax replacement, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
            return document;

        var newRoot = root.ReplaceNode(original, replacement.WithTriviaFrom(original));
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> ReplaceStatementAsync(
        Document document, StatementSyntax original, StatementSyntax replacement, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
            return document;

        var newRoot = root.ReplaceNode(original, replacement.WithTriviaFrom(original));
        return document.WithSyntaxRoot(newRoot);
    }
}
