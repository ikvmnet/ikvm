<#
.SYNOPSIS
    Decides which tests the IKVM workflow runs, and on what.

.DESCRIPTION
    Returns an object with these properties:

      matrix   the strategy matrix of the 'test' job
      filters  the test filters of the OpenJDK suites in the matrix, by the name that follows the '?'
      summary  a sentence that says which OpenJDK tests were selected, and why

    The OpenJDK tests take most of the time of a run. Unless all of them are asked for, only the 'core' suite
    runs, along with the suites of the areas that the changed files belong to.

.PARAMETER ChangedFiles
    Paths of the changed files, relative to the root of the repository.

.PARAMETER Full
    Runs all of the OpenJDK tests, and IKVM.Tests on macOS.

.PARAMETER AllPlatforms
    Runs on every supported platform and framework. This includes all of the OpenJDK tests.
#>
[CmdletBinding()]
param(
    [string[]] $ChangedFiles = @(),
    [switch] $Full,
    [switch] $AllPlatforms
)

$ErrorActionPreference = 'Stop'

# has to match PartitionCount in IKVM.OpenJDK.Tests.runsettings
$partitionCount = 16

# A change to one of these can affect any of the OpenJDK tests.
$fullTriggers = @(
    '^ext/(openjdk|jtreg)(/|$)',
    '^src/IKVM\.JTReg\.TestAdapter(\.Core)?/',
    '^src/IKVM\.OpenJDK\.Tests/[^/]+\.(csproj|runsettings)$'
)

# Suites of OpenJDK tests.
#   jobs      number of jobs the suite is spread over
#   tests     directories of the tests, below the test suite
#   sample    test suites of which a single partition is added
#   triggers  changed files which add the suite; 'core' always runs
$suites = @(
    @{
        name = 'core'
        jobs = 4
        tests = @{
            'jdk/test' = @(
                'java/lang', 'java/util', 'java/math', 'java/io', 'java/nio', 'java/text',
                'sun/invoke', 'sun/misc', 'sun/reflect', 'sun/util', 'sun/nio', 'sun/text',
                'jdk/lambda', 'vm'
            )
            'nashorn/test' = @('')
        }
        sample = @('langtools/test')
    },
    @{
        name = 'net'
        jobs = 1
        tests = @{
            'jdk/test' = @(
                'java/net', 'com/sun/net', 'com/oracle/net', 'sun/net', 'jdk/net', 'com/sun/nio/sctp',
                'java/rmi', 'sun/rmi'
            )
        }
        triggers = @('^src/lib(net|nio|sctp)/', '^src/IKVM\.(Java|Runtime)[^/]*/(.*/)?(net|rmi)/')
    },
    @{
        name = 'security'
        jobs = 3
        tests = @{
            'jdk/test' = @(
                'java/security', 'javax/crypto', 'javax/xml/crypto', 'javax/security', 'javax/net',
                'com/sun/crypto', 'com/sun/security', 'com/sun/org/apache/xml/internal/security',
                'sun/security', 'lib/security'
            )
        }
        triggers = @(
            '^src/lib(j2gss|j2pkcs11|jaas|krb5|sspi_bridge|sunec|sunmscapi)/',
            '^src/IKVM\.(Java|Runtime)[^/]*/(.*/)?(security|crypto|icedtea_jce)/'
        )
    },
    @{
        name = 'desktop'
        jobs = 2
        tests = @{
            'jdk/test' = @(
                'java/awt', 'com/sun/awt', 'com/apple/eawt', 'sun/awt', 'javax/print', 'sun/pisces', 'sun/java2d',
                'java/beans', 'javax/accessibility', 'javax/swing', 'com/sun/java/swing', 'javax/sound', 'javax/imageio'
            )
        }
        triggers = @(
            '^ext/freetype(/|$)',
            '^src/lib(awt|awt_[a-z]+|fontmanager|freetype|jawt|jnf|jpeg|jsound[a-z]*|lcms|mlib_image|osx|osxapp|osxui)/',
            '^src/IKVM\.(Java|Runtime)[^/]*/(.*/)?(awt|java2d|beans|swing|sound|imageio|print)/'
        )
    },
    @{
        name = 'management'
        jobs = 1
        tests = @{
            'jdk/test' = @('javax/management', 'com/sun/management', 'com/sun/jmx', 'sun/management')
        }
        triggers = @('^src/libmanagement/', '^src/IKVM\.(Java|Runtime)[^/]*/(.*/)?management/')
    }
)

<#
.SYNOPSIS
    Gets the filter which selects the tests one job of a suite runs.
#>
function Get-SuiteFilter($suite, [int] $job) {
    # test names look like 'jdk/test.java/util/zip/ZipFile.ZipEntryFreeTest'
    $names = foreach ($root in $suite.tests.Keys | Sort-Object) {
        foreach ($dir in $suite.tests[$root]) { "FullyQualifiedName~$root.$dir" }
    }

    $filter = '(' + ($names -join '|') + ')'
    if ($suite.jobs -gt 1) {
        $partitions = 0..($partitionCount - 1) | Where-Object { $_ % $suite.jobs -eq $job }
        $filter += '&(' + (($partitions | ForEach-Object { "TestPartition=$_" }) -join '|') + ')'
    }

    # the last job gets the sample
    if ($suite.sample -and $job -eq $suite.jobs - 1) {
        foreach ($root in $suite.sample) {
            $filter = "($filter)|(FullyQualifiedName~$root.&TestPartition=$job)"
        }
    }

    return $filter
}

$sys = @('win-x64', 'linux-x64')
$tfm = @('net472', 'net8.0')

if ($AllPlatforms) {
    $sys += @('linux-arm64', 'osx-x64', 'osx-arm64')
}

$run = @(
    'IKVM.Reflection.Tests',
    'IKVM.CoreLib.Tests',
    'IKVM.Tests',
    'IKVM.Java.Tests',
    'IKVM.Tools.Exporter.Tests',
    'IKVM.Tools.Importer.Tests',
    'IKVM.Tools.Tests',
    'IKVM.MSBuild.Tasks.Tests',
    'IKVM.JTReg.TestAdapter.Tests'
)

# select the OpenJDK tests
$openjdk = @()
$filters = [ordered]@{}
$fullTrigger = $ChangedFiles | Where-Object { $f = $_; $fullTriggers | Where-Object { $f -match $_ } } | Select-Object -First 1

if ($AllPlatforms -or $Full -or $fullTrigger) {
    foreach ($_ in 0..($partitionCount - 1)) {
        $openjdk += "IKVM.OpenJDK.Tests?TestPartition=$_"
    }

    $summary = 'Running all of the OpenJDK tests'
    $summary += $fullTrigger ? ", because ``$fullTrigger`` changed." : '.'
} else {
    $reasons = @('core')
    foreach ($suite in $suites) {
        if ($suite.triggers) {
            $trigger = $ChangedFiles | Where-Object { $f = $_; $suite.triggers | Where-Object { $f -match $_ } } | Select-Object -First 1
            if (-not $trigger) { continue }
            $reasons += "$($suite.name) (because ``$trigger`` changed)"
        }

        foreach ($job in 0..($suite.jobs - 1)) {
            $name = "$($suite.name)-$job"
            $filters[$name] = Get-SuiteFilter $suite $job
            $openjdk += "IKVM.OpenJDK.Tests?$name"
        }
    }

    $summary = "Running part of the OpenJDK tests: $($reasons -join ', '). The nightly run covers all of them. " +
        'To run all of them on a pull request, add the `full-test` label, then push, or re-run the `Test Variables` job.'
}

# .NET Framework only exists on Windows
$exclude = @(foreach ($_ in 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64') { @{ tfm = 'net472'; sys = $_ } })

$include = @(
    @{ run = 'IKVM.Tests'; tfm = 'net8.0'; sys = 'win-x86' },
    @{ run = 'IKVM.MSBuild.Tests'; tfm = 'net10.0'; sys = 'win-x64' },
    @{ run = 'IKVM.NET.Sdk.Tests'; tfm = 'net10.0'; sys = 'win-x64' }
)

# The OpenJDK tests run on the frameworks that there are JRE and JDK archives for.
foreach ($r in $openjdk) {
    $include += @{ run = $r; tfm = 'net472'; sys = 'win-x64' }
    foreach ($s in $sys) {
        $include += @{ run = $r; tfm = 'net10.0'; sys = $s }
    }
}

# macOS runners are scarce, so ordinary pull requests and pushes don't wait for one
if ($Full -or $AllPlatforms) {
    $include += @{ run = 'IKVM.Tests'; tfm = 'net8.0'; sys = 'osx-arm64' }
}

# Add specific net10.0 tests. Most test projects are built for net11.0 as well, but do not run on it here yet.
foreach ($s in $sys) {
    foreach ($r in 'IKVM.CoreLib.Tests', 'IKVM.Tests', 'IKVM.MSBuild.Tasks.Tests', 'IKVM.Tools.Exporter.Tests', 'IKVM.Tools.Importer.Tests', 'IKVM.Tools.Tests', 'IKVM.JTReg.TestAdapter.Tests') {
        $include += @{ run = $r; tfm = 'net10.0'; sys = $s }
    }
}

[pscustomobject]@{
    matrix = [ordered]@{ sys = $sys; tfm = $tfm; run = $run; include = $include; exclude = $exclude }
    filters = $filters
    summary = $summary
}
