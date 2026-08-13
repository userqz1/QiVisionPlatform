// SPDX-License-Identifier: CC0-1.0
// Test runner. Exit code 0 = all passed, 1 = at least one failed.

#include "test_harness.hpp"

#include <cstdio>

namespace spike::test {

int run_all() {
    std::size_t passed = 0;
    std::vector<std::string> failures;

    std::printf("running %zu test(s)\n\n", registry().size());
    for (const TestCase& test : registry()) {
        try {
            test.fn();
            std::printf("  [ ok ] %s\n", test.name);
            ++passed;
        } catch (const TestFailure& failure) {
            std::printf("  [FAIL] %s\n        %s\n", test.name, failure.what());
            failures.emplace_back(test.name);
        } catch (const std::exception& error) {
            std::printf("  [FAIL] %s\n        unexpected exception: %s\n", test.name,
                        error.what());
            failures.emplace_back(test.name);
        } catch (...) {
            std::printf("  [FAIL] %s\n        unexpected non-standard exception\n",
                        test.name);
            failures.emplace_back(test.name);
        }
    }

    std::printf("\n%zu passed, %zu failed, %zu total\n", passed, failures.size(),
                registry().size());
    if (!failures.empty()) {
        std::printf("\nfailed tests:\n");
        for (const std::string& name : failures) {
            std::printf("  - %s\n", name.c_str());
        }
        return 1;
    }
    return 0;
}

}  // namespace spike::test

int main() { return spike::test::run_all(); }
