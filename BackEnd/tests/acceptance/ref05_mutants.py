"""Run with python BackEnd/tests/acceptance/ref05_mutants.py (.NET 10, SQLite)."""
from dataclasses import dataclass
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET


BACKEND = Path(__file__).resolve().parents[2]
API = BACKEND / "src/EMG.WebApi"
TESTS = BACKEND / "tests/EMG.WebApi.Tests"
CLASS = "Ref05AdversarialAcceptanceTests"
MIXED = "DeterministicMixedProjectScenario_ReconcilesAtEveryStepAndFinalState"
MATRIX = "CompleteOperationMatrix_AllSectionsStatesPartiesAndCurrencies_EnforcesRulesAndIsolatesTables"
REFUND = "ReturnsAndCumulativeRefunds_MandatoryRegression_EnforcesRefundCapAndAuditTrail"
FINAL = "FinalAccounts/Services/FinalAccountsService.cs"


@dataclass(frozen=True)
class Mutant:
    name: str
    file: str
    original: str
    replacement: str
    test: str
    assertion: str


MUTANTS = (
    Mutant("direct payments as receipts", FINAL, "egpCash?.OfficeReceipts ?? 0m;",
           "(egpCash?.OfficeReceipts ?? 0m) + egpDirectOwnerPayments;", MIXED,
           "Assert.Equal(expected.OwnerReceipts, curSummary.ActualOwnerReceipts)"),
    Mutant("fees in ordinary liquidity", FINAL, "egpCash?.ConfirmedOfficePosition ?? 0m,",
           "(egpCash?.ConfirmedOfficePosition ?? 0m) + officeActualPayments,", MIXED,
           "Assert.Equal(expected.AvailableLiquidity, curSummary.AvailableProjectLiquidity)"),
    Mutant("double works", FINAL, 'new("EGP", totalOutgoing,', 'new("EGP", 2m * totalOutgoing,', MIXED,
           "Assert.Equal(expected.RecognizedWorks, curSummary!.Works)"),
    Mutant("owner-paid work left outstanding", FINAL, "= egpOutstandingPartyLiabilities,",
           "= egpOutstandingPartyLiabilities + egpDirectOwnerPayments,", MIXED,
           "Assert.Equal(expected.TotalOutstanding, curSummary.OutstandingPartyLiabilities)"),
    Mutant("cross-currency receipts", "Advances/Services/PaymentCustodyGuard.cs",
           "a.Currency == normalizedCurrency && EffectiveStatuses", "EffectiveStatuses", MATRIX,
           "Assert.Equal(expected.OwnerReceipts, liquidity.TotalReceipts)"),
    Mutant("reuse already refunded capacity", "Projects/Services/UnifiedOperationEntryService.cs",
           "lp.RemainingCapacity - priorRefunded", "lp.RemainingCapacity", REFUND,
           "var ex = await Assert.ThrowsAsync<UnifiedOperationValidationException>(() =>"),
    Mutant("cancel independent project receipts", "Transactions/Services/TransactionCorrectionService.AtomicCancel.cs",
           "if (IsCancelled(record)) return;", """if (IsCancelled(record)) return;
        if (record is ExcavationRecord excavation)
            foreach (var receipt in await db.AdvancePayments.Where(a => a.ProjectId == excavation.ProjectId).ToListAsync(ct))
                receipt.Status = "ملغى";""", MIXED,
           "Assert.Equal(expected.OwnerReceipts, liquidity.TotalReceipts)"),
)


def build(project, artifacts, props):
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "--artifacts-path", str(artifacts),
                    "-p:CustomAfterMicrosoftCommonTargets=" + str(props), "-p:NuGetAudit=false",
                    "--verbosity", "quiet"], check=True)


def run_test(dll, folder, test, failure_line=None):
    folder.mkdir()
    name = f"EMG.WebApi.Tests.{CLASS}.{test}"
    run = subprocess.run(["dotnet", "vstest", str(dll), "--TestCaseFilter:FullyQualifiedName=" + name,
                          "--ResultsDirectory:" + str(folder), "--Logger:trx;LogFileName=result.trx"],
                         cwd=folder, capture_output=True, encoding="utf8", errors="replace")
    trx = folder / "result.trx"
    if not trx.exists():
        raise RuntimeError(run.stdout + run.stderr)
    root = ET.parse(trx)
    results = root.findall(".//{*}UnitTestResult")
    if len(results) != 1 or results[0].get("testName") != name:
        raise RuntimeError(f"Expected exactly one result for {name}")
    result = results[0]
    message = result.findtext(".//{*}Message") or ""
    stack = result.findtext(".//{*}StackTrace") or ""
    if failure_line is None:
        valid = run.returncode == 0 and result.get("outcome") == "Passed"
    else:
        marker = "Assert.Throws() Failure: No exception was thrown" if test == REFUND else "Assert.Equal() Failure"
        valid = (run.returncode == 1 and result.get("outcome") == "Failed" and marker in message
                 and re.search(rf"{CLASS}\.cs:line {failure_line}\b", stack))
    if not valid:
        raise RuntimeError(f"{name}: {result.get('outcome')}\n{message}\n{stack}\n{run.stderr}")
    if failure_line:
        print(message.strip(), flush=True)


def main(tmp):
    artifacts = tmp / "artifacts"
    props = tmp / "overlay.targets"
    # Exclude pre-existing conventional obj/bin when SDK output paths move.
    def targets(file=None, overlay=None):
        root = ET.Element("Project")
        group = ET.SubElement(root, "ItemGroup")
        for item in ("Compile", "Content", "None", "EmbeddedResource"):
            ET.SubElement(group, item, Remove="obj/**;bin/**")
        tests = ET.SubElement(root, "ItemGroup", Condition="'$(MSBuildProjectName)' == 'EMG.WebApi.Tests'")
        ET.SubElement(tests, "Compile", Remove=oracle_file.name)
        ET.SubElement(tests, "Compile", Include=str(oracle_file))
        if file:
            group = ET.SubElement(root, "ItemGroup", Condition="'$(MSBuildProjectName)' == 'EMG.WebApi'")
            ET.SubElement(group, "Compile", Remove=str(file))
            ET.SubElement(group, "Compile", Include=str(overlay))
        ET.ElementTree(root).write(props, encoding="utf-8")

    oracle_file = tmp / f"{CLASS}.cs"
    shutil.copyfile(TESTS / oracle_file.name, oracle_file)
    oracle = oracle_file.read_text(encoding="utf-8-sig").splitlines()
    targets()
    build(TESTS / "EMG.WebApi.Tests.csproj", artifacts, props)
    dll, = artifacts.glob("bin/EMG.WebApi.Tests/release/EMG.WebApi.Tests.dll")
    api_dll = dll.with_name("EMG.WebApi.dll")
    baseline = tmp / api_dll.name
    shutil.copyfile(api_dll, baseline)
    for i, m in enumerate(MUTANTS, 1):
        print(f"M{i} {m.name}", flush=True)
        run_test(dll, tmp / f"before-{i}", m.test)
        file = Path("Modules") / m.file
        source = (API / file).read_text(encoding="utf-8-sig")
        if source.count(m.original) != 1:
            raise ValueError(f"Mutation anchor changed in {file}")
        overlay = tmp / f"mutant{i}.cs"
        overlay.write_text(source.replace(m.original, m.replacement), encoding="utf-8")
        targets(file, overlay)
        build(API / "EMG.WebApi.csproj", artifacts, props)
        compiled, = artifacts.glob("bin/EMG.WebApi/release/EMG.WebApi.dll")
        shutil.copyfile(compiled, api_dll)
        lines = [j for j, line in enumerate(oracle, 1) if m.assertion in line]
        if m.test == REFUND:
            lines = [j for j in lines if "ReturnAmount: 4_000m" in oracle[j]]
        line, = lines
        run_test(dll, tmp / f"mutated-{i}", m.test, line)
        shutil.copyfile(baseline, api_dll)
        run_test(dll, tmp / f"restored-{i}", m.test)
        print(f"M{i} detected; restored baseline passed", flush=True)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="emg-ref05-mutants-") as directory:
        main(Path(directory))
