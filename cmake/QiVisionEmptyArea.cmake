function(qivision_add_empty_area target_name)
  if(TARGET "${target_name}")
    message(FATAL_ERROR "Duplicate bootstrap target: ${target_name}")
  endif()

  add_custom_target("${target_name}" ALL)
  set_property(TARGET "${target_name}" PROPERTY FOLDER "P-002 Bootstrap")
endfunction()
