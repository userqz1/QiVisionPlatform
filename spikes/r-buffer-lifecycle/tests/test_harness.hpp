// SPDX-License-Identifier: CC0-1.0
// Minimal test harness. Standard library only — the spike must build with no
// third-party dependency and no package manager (root AGENTS.md P-002 restrictions).

#ifndef SPIKE_TEST_HARNESS_HPP
#define SPIKE_TEST_HARNESS_HPP

#include <exception>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

namespace spike::test {

class TestFailure : public std::exception {
public:
    explicit TestFailure(std::string what) : what_(std::move(what)) {}
    [[nodiscard]] const char* what() const noexcept override { return what_.c_str(); }

private:
    std::string what_;
};

struct TestCase {
    const char* name;
    void (*fn)();
};

inline std::vector<TestCase>& registry() {
    static std::vector<TestCase> cases;
    return cases;
}

struct Registrar {
    Registrar(const char* name, void (*fn)()) { registry().push_back({name, fn}); }
};

[[noreturn]] inline void fail(const std::string& message, const char* file, int line) {
    std::ostringstream out;
    out << message << "\n      at " << file << ':' << line;
    throw TestFailure(out.str());
}

inline void check(bool condition, const char* expr, const char* file, int line) {
    if (!condition) {
        fail(std::string("CHECK failed: ") + expr, file, line);
    }
}

template <typename A, typename B>
void check_eq(const A& actual, const B& expected, const char* actual_expr,
              const char* expected_expr, const char* file, int line) {
    if (!(actual == expected)) {
        std::ostringstream out;
        out << "CHECK_EQ failed: " << actual_expr << " == " << expected_expr
            << "\n      actual   : " << actual << "\n      expected : " << expected;
        fail(out.str(), file, line);
    }
}

int run_all();

}  // namespace spike::test

#define SPIKE_CONCAT_INNER(a, b) a##b
#define SPIKE_CONCAT(a, b) SPIKE_CONCAT_INNER(a, b)

#define SPIKE_TEST(name)                                                        \
    static void name();                                                         \
    static ::spike::test::Registrar SPIKE_CONCAT(registrar_, name){#name, name}; \
    static void name()

#define CHECK(cond) ::spike::test::check((cond), #cond, __FILE__, __LINE__)

#define CHECK_EQ(actual, expected) \
    ::spike::test::check_eq((actual), (expected), #actual, #expected, __FILE__, __LINE__)

#endif  // SPIKE_TEST_HARNESS_HPP
